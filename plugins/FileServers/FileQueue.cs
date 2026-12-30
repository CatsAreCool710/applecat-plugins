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

    public DateTimeOffset? MissingSince { get; set; }

    public string WaitingFor { get; set; } = "";

    /// <summary>The bot said something since, such as that it has a queue.</summary>
    public bool IsAnswered { get; set; }

    /// <summary>It didn't, so it was asked once more.</summary>
    public bool IsAskedAgain { get; set; }

    public string Problem { get; set; } = "";

    public FileTransfer? Transfer { get; set; }

    public bool IsOver => State is WantedState.Done or WantedState.Failed;

    public string Text(bool withNetwork)
    {
        var name = offer.IsUnnamed && Transfer is { } its ? its.Name : offer.Name;
        var pack = offer.Number > 0 ? $" #{offer.Number}" : "";
        var where = withNetwork ? $" on {network.Config.Name}" : "";
        return $"{name}, {offer.Bot}{pack}{where}, {Status}";
    }

    private string Status => State switch
    {
        WantedState.Waiting => WaitingFor.Length > 0 ? $"waiting for {WaitingFor}" : "waiting",
        WantedState.Asked => "asked for",
        WantedState.Running => Transfer?.Percent is { } percent ? $"{percent}%" : "on its way",
        WantedState.Done => "done",
        _ => "failed" + (Problem.Length > 0 ? ": " + Problem : ""),
    };
}

/// <summary>
/// Asks bots for files one after another, so that none gets more requests than it takes.
/// <paramref name="ask"/> sends a request to the channel or, without one, to the bot.
/// </summary>
internal sealed class FileQueue(TimeProvider clock, Action<Wanted, Conversation?> ask)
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

    /// <summary>The channel to ask a bot in: where it offered the file, or the only one that it is in. Everyone there reads the request.</summary>
    /// <param name="isOnlyThere">The file was offered there, so nobody in another channel learns of it.</param>
    internal static Conversation? ChannelWith(ChatNetwork network, string bot, string? wanted, bool isOnlyThere, out string problem, out bool missing)
    {
        var all = network.Conversations.Where(c => c is { Kind: ConversationKind.Channel, IsIn: true } && c.FindPerson(bot) is not null).ToList();
        var found = all.Find(c => network.Names.Equals(c.Name, wanted)) ?? (all.Count == 1 && !isOnlyThere ? all[0] : null);
        missing = found is null && (isOnlyThere || all.Count == 0);
        problem = found is not null ? "" : isOnlyThere ? $"{bot} offered it in {wanted}, and you or the bot aren't there now"
            : all.Count == 0 ? $"{bot} isn't in any of your channels"
            : $"{bot} is in several of your channels. Open the one to ask in, and use /packs list {bot}";
        return found;
    }

    private void Wait(Wanted wanted, string forWhat, string problem, DateTimeOffset now)
    {
        wanted.MissingSince ??= now;
        wanted.WaitingFor = forWhat;
        if (now - wanted.MissingSince >= Patience)
        {
            (wanted.State, wanted.Problem) = (WantedState.Failed, problem);
        }
    }

    // Even a short disconnect can come and go between two turns of the timer.
    public void Disconnected(ChatNetwork network)
    {
        foreach (var one in _all.Where(w => w.Network == network && w.Transfer is null && !w.IsOver))
        {
            (one.State, one.IsAnswered, one.IsAskedAgain) = (WantedState.Waiting, false, false);
            Wait(one, network.Config.Name, $"not connected to {network.Config.Name}", clock.GetUtcNow());
        }

        Changed?.Invoke();
    }

    /// <summary>Asks for whatever may be asked for now, and gives up on what never came.</summary>
    public void Go()
    {
        var now = clock.GetUtcNow();
        foreach (var one in _all.Where(w => w.State == WantedState.Asked && w.Transfer is null))
        {
            if (!one.Network.IsConnected || (one.Offer.IsToChannel
                && ChannelWith(one.Network, one.Offer.Bot, one.Offer.Channel, one.Offer.Channel is not null, out _, out var missing) is null && missing))
            {
                // The bot forgets whoever goes.
                (one.State, one.IsAnswered, one.IsAskedAgain) = (WantedState.Waiting, false, false);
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

        var busy = _all.Where(w => w.State is WantedState.Asked or WantedState.Running).ToList();
        foreach (var next in _all.Where(w => w.State == WantedState.Waiting).ToList())
        {
            var network = next.Network;
            if (!network.IsConnected)
            {
                Wait(next, network.Config.Name, $"not connected to {network.Config.Name}", now);
                continue;
            }

            var offer = next.Offer;
            Conversation? channel = null;
            if (offer.IsToChannel)
            {
                channel = ChannelWith(network, offer.Bot, offer.Channel, isOnlyThere: offer.Channel is not null, out var problem, out var missing);
                if (channel is null)
                {
                    if (missing)
                    {
                        Wait(next, offer.Channel ?? offer.Bot, problem, now);
                    }
                    else
                    {
                        (next.State, next.Problem) = (WantedState.Failed, problem);
                    }

                    continue;
                }
            }

            (next.MissingSince, next.WaitingFor) = (null, "");
            if (busy.Count >= Most || busy.Count(w => IsFrom(w, network, offer.Bot)) >= MostPerBot)
            {
                continue;
            }

            (next.State, next.Since) = (WantedState.Asked, now);
            busy.Add(next);
            ask(next, channel);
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
        (wanted.MissingSince, wanted.WaitingFor) = (null, "");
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
