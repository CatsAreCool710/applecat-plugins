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

using System.Globalization;
using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Irc.Session;

namespace FileServers;

/// <summary>
/// Collects the files that bots offer in channels, to search through, and asks for those that the
/// user wants, one after another.
/// </summary>
public sealed class FileServersPlugin : IPlugin
{
    private const int MostOffers = 100_000;
    private const int MostShown = 2000;
    private const long MostList = 32 * 1024 * 1024;

    private readonly Dictionary<ChatNetwork, OrderedDictionary<string, FileOffer>> _offers = [];

    /// <summary>The bots that were asked for their list, with where, when, and the list on its way.</summary>
    private readonly Dictionary<(ChatNetwork Network, string Bot), (string? Channel, DateTimeOffset Since, FileTransfer? Transfer)> _lists = [];
    private readonly ExtensionSetting _quiet = new("quiet", "Don't read out what bots offer here", "off") { Kind = ExtensionSettingKind.Switch };
    private readonly ListContent _found;
    private readonly ListContent _wanted;
    private Extension _applecat = null!;
    private FileQueue _queue = null!;
    private Func<string> _accepts = static () => "on";
    private string _words = "";
    private ChatNetwork? _network;
    private bool _isStale;

    public FileServersPlugin()
    {
        _found = new ListContent("Files that bots offer")
        {
            About = "What bots have offered since AppleCat started, and what is in the lists that you got from them.",
            Empty = "Nothing found. Bots tell of their files every now and then, and /packs list BOT asks one for all of them",
            HasFilter = true,
            TakesSeveral = true,
            Buttons =
            [
                new("_Get", rows => Want(_network!, rows.Select(r => (FileOffer)r.Tag!))),
                new("Get this bot's _list", rows => AskList(_network!, ((FileOffer)rows[0].Tag!).Bot)),
                new("_Wanted files", _ => ShowWanted()) { NeedsRow = false },
            ],
        };
        _wanted = new ListContent("Wanted files")
        {
            About = "They are asked for in this order, and AppleCat takes them when they come.",
            Empty = "No files are wanted",
            TakesSeveral = true,
            Buttons =
            [
                new("_Stop", rows => Stop(rows.Select(r => (Wanted)r.Tag!))) { IsFor = r => r.Tag is Wanted { IsOver: false } },
                new("Try _again", rows => rows.Select(r => (Wanted)r.Tag!).ToList().ForEach(_queue.Again)) { IsFor = r => r.Tag is Wanted { State: WantedState.Failed } },
                new("Clear _finished", _ => _queue.Remove(w => w.IsOver)) { NeedsRow = false },
            ],
        };
    }

    public void Start(Extension applecat)
    {
        ArgumentNullException.ThrowIfNull(applecat);
        _applecat = applecat;
        applecat.Title = "File servers";
        applecat.Help = HelpText.All;
        _accepts = applecat.AddSetting(new ExtensionSetting("accept", "Take the files that I asked a bot for without asking me", "on") { Kind = ExtensionSettingKind.Switch });
        Func<string> Number(string name, string label, string usual, int most) => applecat.AddSetting(new ExtensionSetting(name, label, usual) { Kind = ExtensionSettingKind.Number, Least = 1, Most = most });
        var perBot = Number("per_bot", "Files at once from each bot", "1", 20);
        var most = Number("at_once", "Files at once in all", "3", 50);
        var patience = Number("patience", "Give up on a bot that sends nothing for (minutes)", "60", 1440);
        applecat.AddConversationSetting(_quiet, c => c.Kind == ConversationKind.Channel);

        _queue = new FileQueue(applecat.App.Clock, Ask);
        void Apply()
        {
            _queue.MostPerBot = int.Parse(perBot(), CultureInfo.InvariantCulture);
            _queue.Most = int.Parse(most(), CultureInfo.InvariantCulture);
            _queue.Patience = TimeSpan.FromMinutes(int.Parse(patience(), CultureInfo.InvariantCulture));
        }

        Apply();
        applecat.OnSettingChanged((_, _) =>
        {
            Apply();
            _queue.Go();
        });
        _queue.Changed += () =>
        {
            _wanted.Set(_queue.All.Select(w => new ListEntry(w.Number.ToString(CultureInfo.InvariantCulture), w.Text) { Tag = w }));
            var open = _queue.All.Count(w => !w.IsOver);
            applecat.SetStatus("wanted", open == 0 ? null : open == 1 ? "1 file wanted" : $"{open} files wanted");
        };
        applecat.AddTimer(TimeSpan.FromSeconds(5), () =>
        {
            if (_queue.All.Any(w => !w.IsOver))
            {
                // AppleCat doesn't tell of an offer that the user declined. It is only gone from its files.
                foreach (var declined in _queue.All.Where(w => w is { State: WantedState.Asked, Transfer.State: TransferState.Offered } && !applecat.App.Files.All.Contains(w.Transfer)))
                {
                    (declined.State, declined.Problem) = (WantedState.Failed, "you declined it");
                }

                _queue.Go();
            }

            var now = applecat.App.Clock.GetUtcNow();
            foreach (var late in _lists.Where(l => l.Value.Transfer is null && (!l.Key.Network.IsConnected || now - l.Value.Since >= _queue.Patience)).Select(l => l.Key).ToList())
            {
                _lists.Remove(late);
            }

            if (_isStale && _found.IsOpen)
            {
                Fill();
            }
        }, isRepeated: true);

        applecat.OnEvent<MessageEvent>((network, e) =>
        {
            if (!e.IsOwn && e.RelayedBy is null)
            {
                var isPrivate = IsPrivate(network, e);
                if (isPrivate)
                {
                    _queue.Heard(network, e.Sender.Name);
                }

                if (FileOffers.Said(e.Text, e.Sender.Name, isPrivate) is { } offer)
                {
                    Keep(network, [offer with { Channel = isPrivate ? _lists.GetValueOrDefault((network, e.Sender.Name.ToUpperInvariant())).Channel : e.Conversation }]);
                }
            }

            return e;
        });
        applecat.OnShowing((where, line) => where.Kind == ConversationKind.Channel && applecat.Read(_quiet, where) == "on"
            && FileOffers.Said(line.PlainText, line.Sender, isPrivate: false) is not null ? Treatment.NotSpoken | Treatment.NoSound | Treatment.NotCounted : Treatment.Usual);
        applecat.OnFile(Come);
        applecat.AddCommand(
            "packs", "[WORDS], [get BOT NUMBERS], [list BOT], [read FILE [from BOT]], [wanted], [stop], [quiet] or [settings]",
            "Searches the files that bots offer, and gets them one after another", c => RunAsync(c),
            (where, words) => words.Count == 1 ? ["get", "list", "read", "wanted", "stop", "quiet", "settings"]
                : words.Count == 2 && words[1].ToUpperInvariant() is "GET" or "LIST" ? Bots(where.Network) : null);
        applecat.AddAction("file_offers", "Files that bots offer", "", () => Search(applecat.App.Current?.Network, ""));
    }

    private static bool IsPrivate(ChatNetwork network, MessageEvent e) => e.Conversation is not { } name || !network.Rules.IsChannel(name) || e.IsPrivateInChannel;

    private void Say(string text) => _applecat.App.Announcer.Answer(text);

    // ---- Offers.

    private IEnumerable<string> Bots(ChatNetwork network) => _offers.TryGetValue(network, out var known) ? known.Values.Select(o => o.Bot).Distinct(StringComparer.OrdinalIgnoreCase) : [];

    private void Keep(ChatNetwork network, IEnumerable<FileOffer> offers)
    {
        if (!_offers.TryGetValue(network, out var known))
        {
            _offers[network] = known = new(StringComparer.OrdinalIgnoreCase);
        }

        foreach (var offer in offers)
        {
            known[offer.Key] = offer;
        }

        if (known.Count > MostOffers)
        {
            // The oldest go, many at once, since it takes long.
            _offers[network] = new(known.Skip(known.Count - (MostOffers * 9 / 10)), StringComparer.OrdinalIgnoreCase);
        }

        _isStale = true;
    }

    private void Fill()
    {
        _isStale = false;
        var words = _words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var all = _network is not null && _offers.TryGetValue(_network, out var known) ? known.Values : (IEnumerable<FileOffer>)[];
        _found.Set(all.Where(o => words.All(w => o.Text.Contains(w, StringComparison.OrdinalIgnoreCase))).OrderBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(MostShown).Select(o => new ListEntry(o.Key, o.Text) { Tag = o }));
    }

    private bool Search(ChatNetwork? network, string words)
    {
        (_network, _words) = (network, words);
        Fill();
        if (words.Length > 0)
        {
            Say(_found.Rows.Count switch { 0 => $"No file with {words}", MostShown => $"More than {MostShown} files, so not all are listed", 1 => "1 file", var count => $"{count} files" });
            if (_found.Rows.Count == 0)
            {
                return false;
            }
        }

        _applecat.Show(_found);
        return true;
    }

    // ---- Wanting.

    private void Want(ChatNetwork network, IEnumerable<FileOffer> offers)
    {
        var all = offers.ToList();
        var added = all.Count(o => _queue.Add(network, o));
        Say(added == 0 ? "Wanted already" : all.Count == 1 ? $"Getting {all[0].Name}" : $"Getting {added} files");
        _queue.Go();
    }

    private string? Ask(Wanted wanted)
    {
        var offer = wanted.Offer;
        if (!offer.IsToChannel)
        {
            _ = wanted.Network.SendAsync("PRIVMSG", offer.Bot, offer.Request);
            return null;
        }

        if (ChannelWith(wanted.Network, offer.Bot, offer.Channel, isOnlyThere: offer.Channel is not null, out var problem) is not { } channel)
        {
            return problem;
        }

        _ = wanted.Network.SayAsync(channel, offer.Request);
        return null;
    }

    /// <summary>The channel to ask a bot in: where it offered the file, or the only one that it is in. Everyone there reads the request.</summary>
    /// <param name="isOnlyThere">The file was offered there, so nobody in another channel learns of it.</param>
    private static Conversation? ChannelWith(ChatNetwork network, string bot, string? wanted, bool isOnlyThere, out string problem)
    {
        var all = network.Conversations.Where(c => c is { Kind: ConversationKind.Channel, IsIn: true } && c.FindPerson(bot) is not null).ToList();
        var found = all.Find(c => network.Names.Equals(c.Name, wanted)) ?? (all.Count == 1 && !isOnlyThere ? all[0] : null);
        problem = found is not null ? "" : isOnlyThere ? $"{bot} offered it in {wanted}, and you or the bot aren't there now"
            : all.Count == 0 ? $"{bot} isn't in any of your channels"
            : $"{bot} is in several of your channels. Open the one to ask in, and use /packs list {bot}";
        return found;
    }

    private void Stop(IEnumerable<Wanted> which, int lists = 0)
    {
        var all = which.ToList();
        foreach (var one in all)
        {
            if (one.State == WantedState.Asked && one.Offer.Number > 0)
            {
                _ = one.Network.SendAsync("PRIVMSG", one.Offer.Bot, $"xdcc remove #{one.Offer.Number.ToString(CultureInfo.InvariantCulture)}");
            }

            if (one.Transfer is { IsOver: false } transfer)
            {
                _applecat.App.Files.Stop(transfer);
            }
        }

        _queue.Remove(all.Contains);
        var files = all.Count == 1 ? all[0].Offer.Name : $"{all.Count} files";
        Say(lists == 0 ? all.Count == 0 ? "No files are wanted" : "Stopped " + files
            : "Stopped " + (all.Count > 0 ? files + " and " : "") + (lists == 1 ? "a list" : $"{lists} lists"));
    }

    /// <summary>A file is offered or gets on. Only what the user asked for is taken, from the bot that was asked.</summary>
    private void Come(FileTransfer transfer)
    {
        if (transfer.IsSending)
        {
            return;
        }

        if (_queue.Find(transfer) is { } wanted)
        {
            // Without a name, there is no telling whether it is the right one, so the user is asked.
            if (transfer.State == TransferState.Offered && _accepts() == "on" && !wanted.Offer.IsUnnamed && FileOffers.IsSame(wanted.Offer.Name, transfer.Name))
            {
                wanted.Transfer = transfer;
                _ = _applecat.App.Files.AcceptAsync(transfer);
                return;
            }

            _queue.Follow(wanted, transfer);
            return;
        }

        var bot = (transfer.Network, transfer.Nick.ToUpperInvariant());
        if (!_lists.TryGetValue(bot, out var list) || !IsList(transfer.Name) || (list.Transfer is not null && list.Transfer != transfer))
        {
            return;
        }

        _lists[bot] = list with { Transfer = transfer };
        if (transfer.State == TransferState.Offered && transfer.Size <= MostList && _accepts() == "on")
        {
            _ = _applecat.App.Files.AcceptAsync(transfer);
        }
        else if (transfer.IsOver)
        {
            _lists.Remove(bot);
            if (transfer.State == TransferState.Done)
            {
                _ = ReadAsync(transfer.Network, transfer.Path, transfer.Nick, list.Channel, isFromBot: true);
            }
        }
    }

    private static bool IsList(string name) => Path.GetExtension(name).ToUpperInvariant() is ".TXT" or ".ZIP";

    // ---- Lists.

    private bool AskList(ChatNetwork network, string bot)
    {
        // One with numbered packs is asked by itself, and others by their trigger in the channel.
        string? where = null;
        var hasPacks = _offers.TryGetValue(network, out var known) && known.Values.Any(o => o.Number > 0 && network.Names.Equals(o.Bot, bot));
        if (hasPacks)
        {
            _ = network.SendAsync("PRIVMSG", bot, "xdcc list");
        }
        else if (ChannelWith(network, bot, _applecat.App.Current is { } open && open.Network == network ? open.Name : null, isOnlyThere: false, out var problem) is { } channel)
        {
            where = channel.Name;
            _ = network.SayAsync(channel, "@" + bot);
        }
        else
        {
            Say(problem);
            return false;
        }

        _lists[(network, bot.ToUpperInvariant())] = (where, _applecat.App.Clock.GetUtcNow(), null);
        Say($"Asked {bot} for its list");
        return true;
    }

    /// <param name="isFromBot">The bot sent it just now, so it can only offer files of its own, as in a channel. The user knows where any other list is from.</param>
    private async Task<bool> ReadAsync(ChatNetwork network, string path, string bot, string? channel, bool isFromBot = false)
    {
        try
        {
            var others = 0;
            bool IsItsOwn(FileOffer offer)
            {
                var isIts = offer.Bot.Equals(bot, StringComparison.OrdinalIgnoreCase);
                others += isIts ? 0 : 1;
                return isIts;
            }

            var (offers, isCut) = await Task.Run(() => FileOffers.ReadListAsync(path, bot, takes: isFromBot ? IsItsOwn : null));
            if (bot.Length == 0 && offers.Any(o => o.Bot.Length == 0))
            {
                // Packs have only numbers, and don't say whose they are.
                Say($"Say which bot has them: /packs read {path} from BOT");
                return false;
            }

            Keep(network, offers.Select(o => o with { Channel = channel }));
            var leftOut = others == 0 ? "" : $". {(others == 1 ? "1 file in it is" : $"{others} files in it are")} from others than {bot}, and left out";
            Say(offers.Count == 0 ? $"No files that can be asked for are in {Path.GetFileName(path)}{leftOut}" : (isCut ? $"{Path.GetFileName(path)} is very long, so only its first {offers.Count} files were read. /packs searches them"
                : $"{offers.Count} files are in {Path.GetFileName(path)}. /packs searches them") + leftOut);
            return offers.Count > 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException)
        {
            Say($"Couldn't read {Path.GetFileName(path)}: {e.Message}");
            return false;
        }
    }

    // ---- Commands.

    private void ShowWanted()
    {
        _queue.Go();
        _applecat.Show(_wanted);
    }

    private async Task<bool> RunAsync(CommandCall c)
    {
        var at = c.Rest.IndexOf(' ', StringComparison.Ordinal);
        var (word, rest) = at < 0 ? (c.Rest, "") : (c.Rest[..at], c.Rest[at..].Trim());
        switch (word.ToUpperInvariant())
        {
            case "GET":
                at = rest.IndexOf(' ', StringComparison.Ordinal);
                if (at < 0 || FileOffers.Numbers(rest[at..]) is not { } numbers)
                {
                    Say("Usage: /packs get BOT NUMBERS, such as /packs get Bot 3, 5-8");
                    return false;
                }

                var bot = rest[..at];
                Want(c.Network, numbers.Select(n => _offers.TryGetValue(c.Network, out var known) && known.TryGetValue($"{bot}#{n}", out var offer) ? offer
                    : new FileOffer(bot, n, $"pack {n}", "", $"xdcc send #{n.ToString(CultureInfo.InvariantCulture)}", IsToChannel: false) { IsUnnamed = true }));
                return true;
            case "LIST" when rest.Length > 0 && !rest.Contains(' ', StringComparison.Ordinal):
                return AskList(c.Network, rest);
            case "READ" when rest.Length > 0:
                var from = rest.LastIndexOf(" from ", StringComparison.OrdinalIgnoreCase);
                var (file, whose) = from > 0 && !rest[(from + 6)..].Trim().Contains(' ', StringComparison.Ordinal) ? (rest[..from], rest[(from + 6)..].Trim()) : (rest, "");
                return await ReadAsync(c.Network, file.Trim().Trim('"'), whose, c.Conversation.Kind == ConversationKind.Channel ? c.Conversation.Name : null);
            case "WANTED" when rest.Length == 0:
                ShowWanted();
                return true;
            case "STOP" when rest.Length == 0:
                var lists = _lists.Values.ToList();
                _lists.Clear();
                foreach (var list in lists.Where(l => l.Transfer is { IsOver: false }))
                {
                    _applecat.App.Files.Stop(list.Transfer!);
                }

                Stop(_queue.All.Where(w => !w.IsOver), lists.Count);
                return true;
            case "SETTINGS" when rest.Length == 0:
                _applecat.OpenSettings();
                return true;
            case "QUIET" when rest.Length == 0:
                if (c.Conversation.Kind != ConversationKind.Channel)
                {
                    Say("Open a channel first");
                    return false;
                }

                var isQuiet = _applecat.Read(_quiet, c.Conversation) == "off";
                _applecat.Change(_quiet, c.Conversation, isQuiet ? "on" : "off");
                Say(isQuiet ? $"What bots offer in {c.Conversation.Name} isn't read out" : $"What bots offer in {c.Conversation.Name} is read out");
                return true;
            default:
                return Search(c.Network, c.Rest);
        }
    }
}
