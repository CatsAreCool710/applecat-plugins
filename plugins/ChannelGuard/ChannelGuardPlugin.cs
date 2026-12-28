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

using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Irc.Protocol;
using AppleCat.Irc.Session;
using AppleCat.Irc.Text;

namespace ChannelGuard;

/// <summary>
/// Looks after channels where the user is an operator. Everything is off until it is turned on for a
/// channel, and nothing is done without op there.
/// </summary>
public sealed class ChannelGuardPlugin : IPlugin
{
    private const string Counts = "What counts";
    private const string Happens = "What happens";
    private const int MostLocksPerMinute = 3;

    /// <summary>So many people are looked up at a time, so that the server doesn't mind.</summary>
    private const int MostLookUps = 5;

    /// <summary>A quarrel about the modes that is longer ago than this doesn't count any more.</summary>
    private static readonly TimeSpan _quarrelsFade = TimeSpan.FromHours(1);

    private static readonly string[] Actions = ["warn", "kick", "ban", "nothing"];

    private readonly ExtensionSetting _protect = Switch("protect", "Protect this channel from floods, repeats, capitals and unwanted words");
    private readonly ExtensionSetting _words = new("words", "Words that aren't wanted in this channel, one per line (* at an end is a wildcard)") { Kind = ExtensionSettingKind.Lines };
    private readonly ExtensionSetting _ops = new("ops", "Give op to these accounts or masks, one per line") { Kind = ExtensionSettingKind.Lines, WhyNot = People.WhyNot };
    private readonly ExtensionSetting _voices = new("voices", "Give voice to these accounts or masks, one per line (* alone is everyone who joins)") { Kind = ExtensionSettingKind.Lines, WhyNot = People.WhyNotVoice };
    private readonly ExtensionSetting _lock = new("mode_lock", "Modes to keep as they are, such as +nt-s (blank for none)") { WhyNot = WhyNotLock };
    private readonly ExtensionSetting _clones = Switch("clone_notice", "Tell me when several people here have the same address");
    private readonly Dictionary<Conversation, Watch> _watches = [];
    private readonly Dictionary<Conversation, List<DateTimeOffset>> _locked = [];

    /// <summary>Channels whose modes were changed back again and again: how often, and when it was last. After the second time it gives up.</summary>
    private readonly Dictionary<Conversation, (int Count, DateTimeOffset At)> _fights = [];

    /// <summary>Who is looked at in a moment, and whether they just joined. An empty nick is everyone.</summary>
    private readonly Dictionary<Conversation, Dictionary<string, bool>> _waiting = [];

    /// <summary>Whose op or voice was taken since they joined. Someone wanted that, so it stays so.</summary>
    private readonly Dictionary<Conversation, HashSet<string>> _taken = [];

    /// <summary>What the server just told of people who were put on a list, for looking at them next.</summary>
    private readonly Dictionary<Conversation, Dictionary<string, UserInfo>> _known = [];
    private Extension _applecat = null!;
    private Func<string, int> _number = static _ => 0;
    private Func<string, string> _text = static _ => "";

    public void Start(Extension applecat)
    {
        ArgumentNullException.ThrowIfNull(applecat);
        _applecat = applecat;
        applecat.Title = "Channel guard";
        var read = new Dictionary<string, Func<string>>();
        _number = name => int.Parse(read[name](), CultureInfo.InvariantCulture);
        _text = name => read[name]();
        void Number(string tab, string name, string label, int usual, int most, int least = 0) => read[name] = applecat.AddSetting(
            new ExtensionSetting(name, label, usual.ToString(CultureInfo.InvariantCulture)) { Kind = ExtensionSettingKind.Number, Least = least, Most = most, Tab = tab });
        void Step(string name, string label, string usual) => read[name] = applecat.AddSetting(new ExtensionSetting(name, label, usual)
        {
            Kind = ExtensionSettingKind.Choice,
            Choices = [.. Actions],
            ChoiceLabels = ["Warn them privately", "Kick them", "Kick and ban them", "Nothing"],
            Tab = Happens,
        });

        Number(Counts, "flood_lines", "Flood: this many messages (0 for any number)", 6, 100);
        Number(Counts, "flood_seconds", "Within (seconds)", 8, 600, 1);
        Number(Counts, "repeat_times", "Repeats: the same message this many times (0 for any number)", 3, 100);
        Number(Counts, "repeat_seconds", "Repeated within (seconds)", 60, 3600, 1);
        Number(Counts, "caps_percent", "Capitals: this much of a message (percent, 0 to allow them)", 80, 100);
        Number(Counts, "caps_letters", "Only in messages with at least this many letters", 20, 500, 1);
        read["all_words"] = applecat.AddSetting(new ExtensionSetting("all_words", "Words that aren't wanted in any protected channel, one per line (* at an end is a wildcard)") { Kind = ExtensionSettingKind.Lines, Tab = Counts });
        Step("first", "The first time", "warn");
        Step("second", "The second time", "kick");
        Step("third", "After that", "ban");
        Number(Happens, "ban_minutes", "Lift a ban after (minutes, 0 for never)", 30, 10080);
        Number(Happens, "forget_minutes", "Start over after this long without trouble (minutes)", 10, 10080, 1);
        read["spare_voiced"] = applecat.AddSetting(new ExtensionSetting("spare_voiced", "Leave people with voice alone", "on") { Kind = ExtensionSettingKind.Switch, Tab = Happens });
        Number(Happens, "clone_count", "The same address counts as clones from this many people", 2, 100, 2);

        foreach (var setting in new[] { _protect, _words, _ops, _voices, _lock, _clones })
        {
            applecat.AddConversationSetting(setting, IsChannel);
        }

        applecat.OnEvent<MessageEvent>(Heard);
        applecat.OnEvent<JoinedEvent>((network, e) =>
        {
            if (!e.IsHistory && network.Find(e.Channel) is { } channel)
            {
                Forget(channel, e.IsSelf ? null : e.User.Nick);
                if (!e.IsSelf)
                {
                    Later(channel, e.User.Nick, isNew: !e.IsNetjoin);
                }
            }

            return e;
        });
        applecat.OnEvent<NickChangedEvent>((network, e) =>
        {
            foreach (var channel in e.IsHistory ? [] : e.Channels.Select(network.Find).OfType<Conversation>())
            {
                var isNew = false;
                if (_waiting.TryGetValue(channel, out var waiting) && waiting.Remove(e.OldNick, out isNew))
                {
                    waiting[e.NewNick] = isNew;
                }

                if (_taken.TryGetValue(channel, out var taken))
                {
                    foreach (var mode in "ov".Where(m => taken.Remove(m + e.OldNick)))
                    {
                        taken.Add(mode + e.NewNick);
                    }
                }

                Later(channel, e.NewNick, isNew);
            }

            return e;
        });
        applecat.OnEvent<UserChangedEvent>((network, e) =>
        {
            // They logged in, or have another address now.
            if (!e.IsHistory && ((e.After.Account is { Length: > 0 } && e.After.Account != e.Before.Account) || e.After.Host != e.Before.Host || e.After.User != e.Before.User))
            {
                foreach (var channel in network.Conversations.Where(c => IsChannel(c) && c.FindPerson(e.After.Nick) is not null))
                {
                    Later(channel, e.After.Nick);
                }
            }

            return e;
        });
        applecat.OnEvent<MembersEvent>((network, e) =>
        {
            Later(network.Find(e.Channel), "");
            return e;
        });
        applecat.OnEvent<ChannelModeChangedEvent>((network, e) =>
        {
            if (!e.IsHistory && network.Find(e.Channel) is { } where)
            {
                foreach (var change in e.Changes.Where(c => c is { Kind: ModeKind.Status, Mode: 'o' or 'v', Value.Length: > 0 }))
                {
                    _ = change.IsAdded ? TakenIn(where).Remove(change.Mode + change.Value) : TakenIn(where).Add(change.Mode + change.Value);
                }
            }

            var isOwnStatus = e.Changes.Any(c => c is { IsAdded: true, Kind: ModeKind.Status, Value: { } nick } && network.Names.Equals(nick, network.Nick));
            if (isOwnStatus || e.Changes.Any(c => c.Kind is ModeKind.Switch or ModeKind.Setting))
            {
                After(1, () => Keep(network.Find(e.Channel)));
            }

            if (isOwnStatus)
            {
                Later(network.Find(e.Channel), "");
            }

            return e;
        });
        applecat.OnEvent<ChannelModesEvent>((network, e) =>
        {
            After(1, () => Keep(network.Find(e.Channel)));
            return e;
        });
        applecat.OnSettingChanged((name, where) =>
        {
            if (where is not null && name is "ops" or "voices")
            {
                Later(where, "");
            }
            else if (where is not null && name == "mode_lock")
            {
                KeepAnew(where);
            }
        });
        AddCommands();
    }

    private static ExtensionSetting Switch(string name, string label) => new(name, label, "off") { Kind = ExtensionSettingKind.Switch };

    private static bool IsChannel(Conversation where) => where.Kind == ConversationKind.Channel;

    private void After(int seconds, Action run) => _applecat.AddTimer(TimeSpan.FromSeconds(seconds), run, isRepeated: false);

    // ---- Protection.

    private MessageEvent Heard(ChatNetwork network, MessageEvent e)
    {
        // Nobody is told off for what a bridge passes on, or for what was said long ago.
        if (e is { IsOwn: false, IsHistory: false, RelayedBy: null, IsFromServerOperator: false, IsPrivateInChannel: false, Conversation: { } name } && !e.Sender.IsServer
            && !LineRedactor.IsKnownService(e.Sender.Name, e.Sender.Host)
            && network.Find(name) is { } channel && IsChannel(channel) && _applecat.Read(_protect, channel) == "on" && channel.IsOperator && !network.IsBridge(e.Sender.Name))
        {
            var member = channel.FindPerson(e.Sender.Name)?.Member;
            if (member is null || !IsSpared(channel, member))
            {
                Judge(channel, e, member);
            }
        }

        return e;
    }

    private bool IsSpared(Conversation channel, ChannelMember member) =>
        member.User.IsServerOperator
        || (_text("spare_voiced") == "on" ? member.Status.Length > 0 : member.Status.Any(s => s != '+'))
        || People.Has(_applecat.Read(_ops, channel), member.User, channel.Network.Rules.CaseMapping)
        || People.Has(_applecat.Read(_voices, channel), member.User, channel.Network.Rules.CaseMapping);

    private void Judge(Conversation channel, MessageEvent e, ChannelMember? member)
    {
        if (!_watches.TryGetValue(channel, out var watch))
        {
            _watches[channel] = watch = new Watch(_applecat.App.Clock);
        }

        var nick = e.Sender.Name;
        var host = e.Sender.Host ?? member?.User.Host;
        var who = host is null ? nick : $"{e.Sender.User ?? member?.User.User}@{host}";

        // Several people can come from one address, and answer only for themselves. Someone alone there can't start over with a new nick.
        who = channel.People.Count(p => host is not null && string.Equals(p.Member.User.Host, host, StringComparison.OrdinalIgnoreCase)) > 1 ? $"{nick.ToUpperInvariant()}!{who}" : who;
        var limits = new Limits(
            _number("flood_lines"), TimeSpan.FromSeconds(_number("flood_seconds")), _number("repeat_times"), TimeSpan.FromSeconds(_number("repeat_seconds")),
            _number("caps_percent"), _number("caps_letters"),
            [.. $"{_text("all_words")}\n{_applecat.Read(_words, channel)}".Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)]);
        if (watch.See(who, FormattedText.Strip(e.Text), limits) is not { } reason)
        {
            return;
        }

        var step = _text(watch.Offend(who, TimeSpan.FromMinutes(_number("forget_minutes"))) switch { 1 => "first", 2 => "second", _ => "third" });
        var time = _number("ban_minutes") is > 0 and var minutes ? $"-time {minutes}m " : "";
        switch (step)
        {
            case "warn":
                _ = channel.Network.SendAsync("NOTICE", nick, $"{channel.Name}: {reason}. Please stop.");
                Tell(channel, $"Warned {nick}: {reason}");
                break;
            case "kick":
                _ = Commands.DoAsync(_applecat.App, channel, $"/kick {channel.Name} {nick} {reason}");
                break;
            case "ban":
                _ = Commands.DoAsync(_applecat.App, channel, $"/kickban {time}{channel.Name} {nick} {reason}");
                break;
        }
    }

    /// <summary>Says what was done, in the channel's window and aloud.</summary>
    private void Tell(Conversation channel, string text)
    {
        channel.Network.Print(channel, LineKind.Info, Levels.ClientCrap, text);
        if (!channel.IsMuted)
        {
            _applecat.App.Announcer.Hint(_applecat.App.Current == channel ? text : $"{channel.SpokenTitle}: {text}");
        }
    }

    // ---- Op and voice.

    private HashSet<string> TakenIn(Conversation channel) => _taken.TryGetValue(channel, out var taken) ? taken : _taken[channel] = new HashSet<string>(channel.Network.Names);

    /// <summary>They are here anew, or everyone is looked at anew.</summary>
    private void Forget(Conversation channel, string? nick)
    {
        if (nick is null)
        {
            _taken.Remove(channel);
        }
        else if (_taken.TryGetValue(channel, out var taken))
        {
            taken.Remove('o' + nick);
            taken.Remove('v' + nick);
        }
    }

    /// <summary>
    /// Looks at someone, or with no nick at everyone, in a moment: AppleCat knows them by then, and
    /// another operator may have been faster. Those who come meanwhile are looked at together, such
    /// as when servers find each other again.
    /// </summary>
    private void Later(Conversation? channel, string nick, bool isNew = false)
    {
        if (channel is null || !IsChannel(channel) || channel.Network.Names.Equals(nick, channel.Network.Nick)
            || (_applecat.Read(_ops, channel).Length == 0 && _applecat.Read(_voices, channel).Length == 0 && _applecat.Read(_clones, channel) != "on"))
        {
            return;
        }

        if (_waiting.TryGetValue(channel, out var waiting))
        {
            waiting[nick] = isNew || waiting.GetValueOrDefault(nick);
            return;
        }

        _waiting[channel] = new Dictionary<string, bool>(channel.Network.Names) { [nick] = isNew };
        After(RandomNumberGenerator.GetInt32(1, 4), () =>
        {
            if (_waiting.Remove(channel, out var who) && channel.IsIn)
            {
                _ = GreetAsync(channel, who);
                TellClones(channel, who);
            }
        });
    }

    private void TellClones(Conversation channel, Dictionary<string, bool> who)
    {
        var names = channel.Network.Names;
        if (_applecat.Read(_clones, channel) == "on")
        {
            foreach (var same in Clones(channel))
            {
                var joined = same.Where(p => who.GetValueOrDefault(p.Nick)).Select(p => p.Nick).ToList();
                var others = same.Where(p => !joined.Contains(p.Nick, names)).Select(p => p.Nick).ToList();
                if (joined.Count > 0)
                {
                    Tell(channel, others.Count > 0 ? $"{Join(joined)} {(joined.Count == 1 ? "has" : "have")} the same address as {Join(others)}" : $"{Join(joined)} have the same address");
                }
            }
        }
    }

    private async Task GreetAsync(Conversation channel, Dictionary<string, bool> who)
    {
        if (!channel.IsOperator)
        {
            return;
        }

        var network = channel.Network;
        var found = _known.Remove(channel, out var told) ? told : new Dictionary<string, UserInfo>(network.Names);
        var (opsThen, voicesThen) = (_applecat.Read(_ops, channel), _applecat.Read(_voices, channel));
        var accounts = People.Accounts($"{opsThen}\n{voicesThen}");
        var others = new Dictionary<string, bool>(network.Names);
        if (accounts.Count > 0)
        {
            // Not every server says who is logged in when they join, and nobody says it of those who
            // were there first. Of many, only those are asked about who look like someone listed.
            var unknown = channel.People.Where(p => IsMeant(p.Nick) && p.Status.Length == 0 && string.IsNullOrEmpty(p.Member.User.Account) && !found.ContainsKey(p.Nick) && !network.Names.Equals(p.Nick, network.Nick)
                    && (accounts.Contains(p.Nick) || (who.GetValueOrDefault(p.Nick) && !network.Capabilities.Contains("extended-join"))))
                .Select(p => p.Nick).ToList();
            foreach (var nick in unknown.Skip(MostLookUps))
            {
                others[nick] = who.GetValueOrDefault(nick);
            }

            foreach (var user in (await Task.WhenAll(unknown.Take(MostLookUps).Select(network.LookUpAsync))).OfType<UserInfo>())
            {
                found[user.Nick] = user;
            }
        }

        if (!channel.IsIn || !channel.IsOperator)
        {
            return;
        }

        // The lists may be others by now. Whoever was added meanwhile is looked at by itself.
        var (ops, voices) = (_applecat.Read(_ops, channel), _applecat.Read(_voices, channel));
        var own = channel.FindPerson(network.Nick)?.Status ?? "";
        var taken = TakenIn(channel);
        var mapping = network.Rules.CaseMapping;
        var given = new List<(char Mode, string Nick)>();
        foreach (var person in channel.People.Where(p => IsMeant(p.Nick) && !network.Names.Equals(p.Nick, network.Nick)))
        {
            // Someone else may have the nick by now.
            var user = person.Member.User;
            if (found.TryGetValue(person.Nick, out var known) && (user.Host is null || known.Host == user.Host))
            {
                user = known;
            }

            if (!person.Status.AsSpan().ContainsAny("~&!@") && own.AsSpan().ContainsAny("~&!@") && !taken.Contains('o' + person.Nick) && People.Has(opsThen, user, mapping) && People.Has(ops, user, mapping))
            {
                given.Add(('o', person.Nick));
            }
            else if (person.Status.Length == 0 && !taken.Contains('v' + person.Nick)
                && ((People.Has(voicesThen, user, mapping) && People.Has(voices, user, mapping))
                    || (who.GetValueOrDefault(person.Nick) && People.HasEveryone(voicesThen) && People.HasEveryone(voices))))
            {
                given.Add(('v', person.Nick));
            }
        }

        foreach (var some in given.Chunk(Math.Clamp(network.Rules.ModesPerLine, 1, 12)))
        {
            await network.SendAsync("MODE", [channel.Name, "+" + string.Concat(some.Select(s => s.Mode)), .. some.Select(s => s.Nick)]);
        }

        if (others.Count > 0)
        {
            After(2, () => _ = GreetAsync(channel, others));
        }

        bool IsMeant(string nick) => who.ContainsKey("") || who.ContainsKey(nick);
    }

    // ---- Modes.

    private static string? WhyNotLock(string text)
    {
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return null;
        }

        if (words[0][0] is not ('+' or '-') || !words[0].Any(char.IsAsciiLetter) || !words[0].All(c => c is '+' or '-' || char.IsAsciiLetter(c)))
        {
            return "Modes begin with + or -, such as +nt-s, and their values follow after a space";
        }

        if (words.Skip(1).Any(w => w[0] is '+' or '-'))
        {
            return "Write the modes in one word, such as +nt-s, and their values after it";
        }

        if (words[0].FirstOrDefault(c => "ovhbeI".Contains(c, StringComparison.Ordinal)) is not '\0' and var other)
        {
            return $"{other} is for people or for a list, and can't be kept";
        }

        var (isAdded, values) = (true, 0);
        foreach (var sign in words[0])
        {
            if (isAdded && sign == 'k')
            {
                // It would be saved with the settings, and be in every copy of them.
                return "The key of a channel is a secret, and can't be kept here";
            }

            isAdded = sign == '+' || (sign != '-' && isAdded);
            values += isAdded && sign == 'l' ? 1 : 0;
        }

        return values > words.Length - 1 ? "+l needs a value, such as +ntl 50" : null;
    }

    /// <summary>The user wants it, whatever happened before.</summary>
    private void KeepAnew(Conversation channel)
    {
        _locked.Remove(channel);
        _fights.Remove(channel);
        After(1, () => Keep(channel));
    }

    private bool HasGivenUp(Conversation channel) => _fights.GetValueOrDefault(channel).Count > 1;

    /// <summary>Puts back what differs from the modes that the user wants kept.</summary>
    private void Keep(Conversation? channel)
    {
        if (channel is null || !IsChannel(channel) || !channel.IsIn || !channel.IsOperator || HasGivenUp(channel) || _applecat.Read(_lock, channel).Trim() is not { Length: > 0 } wanted)
        {
            return;
        }

        if (WhyNotLock(wanted) is { } wrong)
        {
            // From a version that took a key.
            Tell(channel, $"The modes of {channel.Name} aren't kept any more. {wrong}. Set the others again with /modelock");
            _applecat.Change(_lock, channel, "");
            return;
        }

        if (!channel.KnowsModes)
        {
            // Its answer comes back here.
            _ = channel.Network.AskModesAsync(channel);
            return;
        }

        var words = wanted.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var changes = ModeChange.ParseChannel(words[0], words.Skip(1), channel.Network.Rules)
            .Where(c => c.Kind is ModeKind.Switch or ModeKind.Setting)
            .Where(c => c.IsAdded ? !channel.HasMode(c.Mode) || (c.Value is not null && !IsSame(channel.ModeValue(c.Mode), c.Value)) : channel.HasMode(c.Mode))
            .ToImmutableArray();
        if (changes.IsEmpty)
        {
            return;
        }

        // Another program may want it otherwise, and the two would go on forever.
        var now = _applecat.App.Clock.GetUtcNow();
        var times = _locked.TryGetValue(channel, out var known) ? known : _locked[channel] = [];
        times.RemoveAll(t => now - t > TimeSpan.FromMinutes(1));
        if (times.Count >= MostLocksPerMinute)
        {
            if (times.Count == MostLocksPerMinute)
            {
                times.Add(now);
                _fights[channel] = (_fights.TryGetValue(channel, out var last) && now - last.At < _quarrelsFade ? last.Count + 1 : 1, now);
                if (HasGivenUp(channel))
                {
                    Tell(channel, $"Someone keeps changing the modes back, so {wanted} isn't kept any more. Type /modelock {wanted} to go on");
                    return;
                }

                Tell(channel, $"Someone keeps changing the modes back, so {wanted} waits for a minute");
                After(61, () => Keep(channel));
            }

            return;
        }

        times.Add(now);
        var modes = string.Concat(changes.Select(c => $"{(c.IsAdded ? '+' : '-')}{c.Mode}"));
        var values = changes.Select(c => c.IsAdded ? c.Value : c.Mode == 'k' ? channel.ModeValue('k') ?? "*" : null).OfType<string>();
        _ = channel.Network.SendAsync("MODE", [channel.Name, modes, .. values]);
    }

    /// <summary>A server may write a number its own way, such as 50 for 050.</summary>
    private static bool IsSame(string? value, string wanted) => value == wanted
        || (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var one) && int.TryParse(wanted, NumberStyles.None, CultureInfo.InvariantCulture, out var other) && one == other);

    // ---- Clones.

    private List<List<Person>> Clones(Conversation channel) =>
    [
        .. channel.People.Where(p => p.Member.User is { Host.Length: > 0, IsBot: false } && !channel.Network.IsBridge(p.Nick))
            .GroupBy(p => p.Member.User.Host!, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() >= _number("clone_count")).OrderByDescending(g => g.Count()).Select(g => g.ToList()),
    ];

    private static string Join(IEnumerable<string> names) => string.Join(", ", names);

    // ---- Commands.

    private void AddCommands()
    {
        _applecat.AddCommand("protect", "[on, off or settings]", "Protects the open channel from floods, repeats, capitals and unwanted words, or tells whether it does", c =>
        {
            if (c.Rest.Equals("settings", StringComparison.OrdinalIgnoreCase))
            {
                _applecat.OpenSettings();
                return Task.FromResult(true);
            }

            return Set(c, _protect, c.Rest.ToUpperInvariant() switch { "" => null, "ON" => "on", "OFF" => "off", _ => c.Rest },
                on => on == "on" ? $"{c.Conversation.Name} is protected{(c.Conversation.IsOperator ? "" : ". You need op there for it to do anything")}{(HidesFromUs(c.Conversation) ? ". It can't see what is said there, though: the channel is encrypted, and scripts and plugins don't see that unless you allow it in Settings" : "")}" : $"{c.Conversation.Name} isn't protected");
        }, (_, words) => words.Count == 1 ? ["on", "off", "settings"] : null);
        AddList("autoop", "op", _ops);
        AddList("autovoice", "voice", _voices);
        _applecat.AddCommand("modelock", "[MODES or off]", "Keeps the modes of the open channel as you say, such as +nt-s, or tells which are kept", c =>
        {
            if (IsChannel(c.Conversation) && c.Rest.Length > 0 && c.Rest.Trim() == _applecat.Read(_lock, c.Conversation).Trim())
            {
                // The same modes again change no setting, but it may have given up on them.
                KeepAnew(c.Conversation);
            }

            return Set(c, _lock, c.Rest.Length == 0 ? null : c.Rest.Equals("off", StringComparison.OrdinalIgnoreCase) ? "" : c.Rest,
                modes => modes.Length == 0 ? $"No modes are locked in {c.Conversation.Name}"
                    : HasGivenUp(c.Conversation) ? $"{modes} isn't kept in {c.Conversation.Name} any more, because someone kept changing the modes back. Type /modelock {modes} to go on"
                    : $"{c.Conversation.Name} keeps {modes}{(c.Conversation.IsOperator ? "" : " once you have op")}");
        },
            (_, words) => words.Count == 1 ? ["off", "+nt"] : null);
        _applecat.AddCommand("clones", "", "Lists people in the open channel who have the same address", c =>
        {
            if (!IsChannel(c.Conversation))
            {
                return NotHere(c);
            }

            var groups = Clones(c.Conversation);
            foreach (var group in groups)
            {
                c.Show($"{group[0].Member.User.Host}: {Join(group.Select(p => p.Nick))}");
            }

            var unknown = c.Conversation.People.Count(p => p.Member.User.Host is not { Length: > 0 });
            c.App.Announcer.Answer((groups.Count == 0 ? "Nobody has the same address" : groups.Count == 1
                    ? $"{groups[0].Count} people have the same address: {Join(groups[0].Select(p => p.Nick))}" : $"{groups.Count} addresses are shared, by {groups.Sum(g => g.Count)} people")
                + (unknown > 0 ? $". The address of {unknown} isn't known yet" : ""));
            return Task.FromResult(true);
        });
        _applecat.AddAction(new ExtensionAction("protect", "Protect this channel", t => _ = Toggle(t.Conversation, _protect)) { Place = ActionPlace.Conversation, Group = "Channel guard", IsFor = IsForChannel, IsOn = t => IsOn(t, _protect) });
        _applecat.AddAction(new ExtensionAction("clone_notice", "Tell me about clones", t => _ = Toggle(t.Conversation, _clones)) { Place = ActionPlace.Conversation, Group = "Channel guard", IsFor = IsForChannel, IsOn = t => IsOn(t, _clones) });
        _applecat.AddAction(new ExtensionAction("clones", "Find clones", t => _ = Commands.DoAsync(_applecat.App, t.Conversation!, "/clones")) { Place = ActionPlace.Conversation, Group = "Channel guard", IsFor = IsForChannel });
        foreach (var (name, title, setting) in new[] { ("auto_op", "Always give op here", _ops), ("auto_voice", "Always give voice here", _voices) })
        {
            _applecat.AddAction(new ExtensionAction(name, title, t => _ = ChangeListAsync(t.Conversation!, setting, t.Nick, adds: !IsListed(t, setting)))
            {
                Place = ActionPlace.Nick,
                Group = "Channel guard",
                IsFor = t => IsForChannel(t) && t.Nick.Length > 0,
                IsOn = t => IsListed(t, setting),
            });
        }
    }

    private bool HidesFromUs(Conversation where) => where.IsEncrypted && !_applecat.App.Preferences.ScriptsReadEncrypted;

    private static bool IsForChannel(ActionTarget target) => target.Conversation is { } where && IsChannel(where);

    private bool IsOn(ActionTarget target, ExtensionSetting setting) => target.Conversation is { } where && _applecat.Read(setting, where) == "on";

    private bool IsListed(ActionTarget target, ExtensionSetting setting) => target.Conversation is { } where && where.FindPerson(target.Nick) is { } person
        && People.Has(_applecat.Read(setting, where), person.Member.User, where.Network.Rules.CaseMapping);

    private Task Toggle(Conversation? where, ExtensionSetting setting)
    {
        if (where is not null)
        {
            var isOn = _applecat.Read(setting, where) != "on";
            _applecat.App.Announcer.Answer(_applecat.Change(setting, where, isOn ? "on" : "off") ?? $"{setting.Label}: {(isOn ? "on" : "off")}");
        }

        return Task.CompletedTask;
    }

    private static Task<bool> NotHere(CommandCall c)
    {
        c.App.Announcer.Answer("Open a channel first");
        return Task.FromResult(false);
    }

    /// <summary>Changes a setting of the open channel, or with null only tells what it is.</summary>
    private Task<bool> Set(CommandCall c, ExtensionSetting setting, string? value, Func<string, string> tell)
    {
        if (!IsChannel(c.Conversation))
        {
            return NotHere(c);
        }

        var wrong = value is null ? null : _applecat.Change(setting, c.Conversation, value);
        c.App.Announcer.Answer(wrong ?? tell(_applecat.Read(setting, c.Conversation)));
        return Task.FromResult(wrong is null);
    }

    private void AddList(string command, string what, ExtensionSetting setting) => _applecat.AddCommand(
        command, "[add or remove] [NICK, ACCOUNT or MASK]", $"Gives {what} to people when they join the open channel, or lists them. They are known by their account, never by their nick alone",
        c =>
        {
            var words = c.Rest.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (!IsChannel(c.Conversation))
            {
                return NotHere(c);
            }

            if (words is [var verb, var who] && verb.ToUpperInvariant() is "ADD" or "REMOVE")
            {
                return ChangeListAsync(c.Conversation, setting, who, verb.Equals("add", StringComparison.OrdinalIgnoreCase));
            }

            var listed = People.Read(_applecat.Read(setting, c.Conversation));
            c.App.Announcer.Answer(words.Length > 0 ? $"Usage: /{command} add NICK, or /{command} remove ACCOUNT"
                : listed.Count == 0 ? $"Nobody gets {what} by themselves in {c.Conversation.Name}" : $"{what} in {c.Conversation.Name} for: {Join(listed.Select(l => l == People.Everyone ? "everyone who joins" : l))}");
            return Task.FromResult(words.Length == 0);
        },
        (where, words) => words.Count == 1 ? ["add", "remove"] : words.Count > 2 ? null
            : words[1].Equals("remove", StringComparison.OrdinalIgnoreCase) ? People.Read(_applecat.Read(setting, where)) : where.People.Select(p => p.Nick));

    private async Task<bool> ChangeListAsync(Conversation channel, ExtensionSetting setting, string who, bool adds)
    {
        var isMask = who.AsSpan().ContainsAny("!@*?");
        var user = channel.FindPerson(who)?.Member.User;
        if (adds && !isMask && string.IsNullOrEmpty(user?.Account))
        {
            // Not known isn't the same as not logged in.
            if (await channel.Network.LookUpAsync(who) is { } now)
            {
                user = now;
                (_known.TryGetValue(channel, out var known) ? known : _known[channel] = new Dictionary<string, UserInfo>(channel.Network.Names))[now.Nick] = now;
            }
        }

        var listed = People.Read(_applecat.Read(setting, channel)).ToList();
        string entry, answer;
        if (!adds)
        {
            // Every entry that fits them, or the menu would still say that they are listed.
            var gone = listed.Where(l => l.Equals(who, StringComparison.OrdinalIgnoreCase) || (user is not null && People.Has(l, user, channel.Network.Rules.CaseMapping))).ToList();
            listed.RemoveAll(gone.Contains);
            if (gone.Count == 0)
            {
                _applecat.App.Announcer.Answer($"{who} isn't on the list");
                return false;
            }

            answer = $"Removed {Join(gone)}";
        }
        else
        {
            if (isMask)
            {
                (entry, answer) = (who, who == People.Everyone ? "Everyone who joins gets it" : $"Added {who}");
            }
            else if (user is null)
            {
                (entry, answer) = (who, $"Added the account {who}. Nobody with that nick is here to check it by");
            }
            else if (user.Account is { Length: > 0 } account)
            {
                (entry, answer) = (account, account.Equals(who, StringComparison.OrdinalIgnoreCase) ? $"Added {account}" : $"Added {who}, by the account {account}");
            }
            else if (setting == _voices && user is { Host: { Length: > 0 } host, User: { Length: > 0 } name })
            {
                (entry, answer) = ($"*!{name}@{host}", $"{who} isn't logged in to an account, so they are known by their address: added *!{name}@{host}");
            }
            else
            {
                // The nick may belong to anyone tomorrow, and the address too.
                _applecat.App.Announcer.Answer($"{who} isn't logged in to an account, so nobody could tell for sure who it is next time. "
                    + (user.Host is { Length: > 0 } address ? $"A mask works too, such as *!*@{address}" : "A mask works too, such as *!*@example.org"));
                return false;
            }

            if (listed.Contains(entry, StringComparer.OrdinalIgnoreCase))
            {
                _applecat.App.Announcer.Answer($"{entry} is on the list already");
                return true;
            }

            listed.Add(entry);

            // Someone who is put on the list gets it, even if it was taken from them a while ago.
            foreach (var person in channel.People.Where(p => People.Has(entry, p.Member.User, channel.Network.Rules.CaseMapping) || channel.Network.Names.Equals(p.Nick, who)))
            {
                TakenIn(channel).Remove((setting == _ops ? 'o' : 'v') + person.Nick);
            }
        }

        var wrong = _applecat.Change(setting, channel, string.Join('\n', listed));
        _applecat.App.Announcer.Answer(wrong ?? answer);
        return wrong is null;
    }
}
