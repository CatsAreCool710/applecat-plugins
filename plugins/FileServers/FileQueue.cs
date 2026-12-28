// Plugins for AppleCat
// Copyright (C) 2026 Jeremiah Ticket
//
// This program is free software: you can redistribute it and/or modify it under
// the terms of the GNU General Public License as published by the Free Software
// Foundation, either version 3 of the License, or (at your option) any later
// version.
//
// This program is distributed in the hope that it will be useful, but WITHOUT ANY
// WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A
// PARTICULAR PURPOSE. See the GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License along with
// this program. If not, see <https://www.gnu.org/licenses/>.
//
// SPDX-License-Identifier: GPL-3.0-or-later

using AppleCat.Core;

namespace FileServers;

internal enum WantedState
{
    /// <summary>Its turn hasn't come.</summary>
    Waiting,

    /// <summary>The bot was asked and hasn't sent it.</summary>
    Asked,
    Running,
    Done,
    Failed,
}

/// <summary>A file that the user wants.</summary>
internal sealed class Wanted(ChatNetwork network, FileOffer offer, int number)
{
    public ChatNetwork Network => network;

    public FileOffer Offer => offer;

    public int Number => number;

    public WantedState State { get; set; }

    public DateTimeOffset Since { get; set; }

    /// <summary>The bot said something since, such as that it has a queue.</summary>
    public bool IsAnswered { get; set; }

    /// <summary>It didn't, so it was asked once more.</summary>
    public bool IsAskedAgain { get; set; }

    public string Problem { get; set; } = "";

    public FileTransfer? Transfer { get; set; }

    public bool IsOver => State is WantedState.Done or WantedState.Failed;

    public string Text => $"{(offer.IsUnnamed && Transfer is { } its ? its.Name : offer.Name)}, {offer.Bot}, " + State switch
    {
        WantedState.Waiting => "waiting",
        WantedState.Asked => "asked for",
        WantedState.Running => Transfer?.Percent is { } percent ? $"{percent}%" : "on its way",
        WantedState.Done => "done",
        _ => "failed" + (Problem.Length > 0 ? ": " + Problem : ""),
    };
}

/// <summary>
/// Asks bots for files one after another, so that none gets more requests than it takes.
/// <paramref name="ask"/> sends a request, and says what is wrong if it can't.
/// </summary>
internal sealed class FileQueue(TimeProvider clock, Func<Wanted, string?> ask)
{
    private readonly List<Wanted> _all = [];
    private int _last;

    public IReadOnlyList<Wanted> All => _all;

    /// <summary>How many files at once: from each bot, and in all.</summary>
    public int MostPerBot { get; set; } = 1;

    public int Most { get; set; } = 3;

    /// <summary>How long a bot may take until it sends something. Many have a queue of their own.</summary>
    public TimeSpan Patience { get; set; } = TimeSpan.FromHours(1);

    /// <summary>How long it may say nothing at all. The request can have got lost, or the bot not know of the file any more.</summary>
    public static readonly TimeSpan Silence = TimeSpan.FromMinutes(2);

    public event Action? Changed;

    /// <summary>Wants a file. False when it is wanted already.</summary>
    public bool Add(ChatNetwork network, FileOffer offer)
    {
        if (_all.Exists(w => !w.IsOver && w.Network == network && w.Offer.Key.Equals(offer.Key, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        _all.RemoveAll(w => w.IsOver && w.Network == network && w.Offer.Key.Equals(offer.Key, StringComparison.OrdinalIgnoreCase));
        _all.Add(new Wanted(network, offer, ++_last));
        return true;
    }

    /// <summary>Asks for whatever may be asked for now, and gives up on what never came.</summary>
    public void Go()
    {
        var now = clock.GetUtcNow();
        foreach (var one in _all.Where(w => w.State == WantedState.Asked && w.Transfer is null))
        {
            if (!one.Network.IsConnected)
            {
                // The bot forgets whoever goes.
                (one.State, one.IsAnswered) = (WantedState.Waiting, false);
            }
            else if (now - one.Since >= (one.IsAnswered || Patience < Silence ? Patience : Silence))
            {
                if (one.IsAnswered || one.IsAskedAgain)
                {
                    (one.State, one.Problem) = (WantedState.Failed, one.IsAnswered ? "it never came" : "no answer");
                }
                else
                {
                    (one.State, one.IsAskedAgain) = (WantedState.Waiting, true);
                }
            }
        }

        foreach (var next in _all.Where(w => w.State == WantedState.Waiting && w.Network.IsConnected).ToList())
        {
            var busy = _all.Where(w => w.State is WantedState.Asked or WantedState.Running).ToList();
            if (busy.Count >= Most)
            {
                break;
            }

            if (busy.Count(w => IsFrom(w, next.Network, next.Offer.Bot)) >= MostPerBot)
            {
                continue;
            }

            (next.State, next.Since) = (WantedState.Asked, now);
            if (ask(next) is { } problem)
            {
                (next.State, next.Problem) = (WantedState.Failed, problem);
            }
        }

        Changed?.Invoke();
    }

    /// <summary>The wanted file that a transfer is, or null. The name has to fit, so that a bot can't send something else.</summary>
    public Wanted? Find(FileTransfer transfer) => _all.Find(w => w.Transfer == transfer)
        ?? _all.Find(w => w.State == WantedState.Asked && !w.Offer.IsUnnamed && IsFrom(w, transfer.Network, transfer.Nick) && FileOffers.IsSame(w.Offer.Name, transfer.Name))
        ?? _all.Find(w => w.State == WantedState.Asked && w.Offer.IsUnnamed && IsFrom(w, transfer.Network, transfer.Nick));

    /// <summary>A bot said something to the user.</summary>
    public void Heard(ChatNetwork network, string bot)
    {
        foreach (var one in _all.Where(w => w.State == WantedState.Asked && IsFrom(w, network, bot)))
        {
            one.IsAnswered = true;
        }
    }

    /// <summary>Takes over how far a transfer is.</summary>
    public void Follow(Wanted wanted, FileTransfer transfer)
    {
        wanted.Transfer = transfer;
        (wanted.State, wanted.Problem) = transfer.State switch
        {
            TransferState.Done => (WantedState.Done, ""),
            TransferState.Failed => (WantedState.Failed, transfer.Problem.TrimEnd('.')),
            TransferState.Offered => (wanted.State, ""),
            _ => (WantedState.Running, ""),
        };
        Go();
    }

    public void Again(Wanted wanted)
    {
        (wanted.State, wanted.Problem, wanted.Transfer) = (WantedState.Waiting, "", null);
        (wanted.IsAnswered, wanted.IsAskedAgain) = (false, false);
        _all.Remove(wanted);
        _all.Add(wanted);
        Go();
    }

    public void Remove(Predicate<Wanted> which)
    {
        _all.RemoveAll(which);
        Go();
    }

    private static bool IsFrom(Wanted wanted, ChatNetwork network, string bot) => wanted.Network == network && network.Names.Equals(wanted.Offer.Bot, bot);
}
