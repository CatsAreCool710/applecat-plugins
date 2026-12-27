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

    private static readonly string[] Actions = ["warn", "kick", "ban", "nothing"];

    private readonly ExtensionSetting _protect = Switch("protect", "Protect this channel from floods, repeats, capitals and unwanted words");
    private readonly ExtensionSetting _words = new("words", "Words that aren't wanted in this channel, one per line (* at an end is a wildcard)") { Kind = ExtensionSettingKind.Lines };
    private readonly ExtensionSetting _ops = new("ops", "Give op to these accounts or masks, one per line") { Kind = ExtensionSettingKind.Lines, WhyNot = People.WhyNot };
    private readonly ExtensionSetting _voices = new("voices", "Give voice to these accounts or masks, one per line") { Kind = ExtensionSettingKind.Lines, WhyNot = People.WhyNot };
    private readonly ExtensionSetting _lock = new("mode_lock", "Modes to keep as they are, such as +nt-s (blank for none)") { WhyNot = WhyNotLock };
    private readonly ExtensionSetting _clones = Switch("clone_notice", "Tell me when several people here have the same address");
    private readonly Dictionary<Conversation, Watch> _watches = [];
    private readonly Dictionary<Conversation, List<DateTimeOffset>> _locked = [];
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
            Later(network, e.Channel, e.User.Nick);
            return e;
        });
        applecat.OnEvent<UserChangedEvent>((network, e) =>
        {
            if (e.After.Account is { Length: > 0 } && e.After.Account != e.Before.Account)
            {
                foreach (var channel in network.Conversations.Where(IsChannel))
                {
                    Later(network, channel.Name, e.After.Nick);
                }
            }

            return e;
        });
        applecat.OnEvent<MembersEvent>((network, e) =>
        {
            Later(network, e.Channel, null);
            return e;
        });
        applecat.OnEvent<ChannelModeChangedEvent>((network, e) =>
        {
            var isOwnStatus = e.Changes.Any(c => c is { IsAdded: true, Kind: ModeKind.Status, Value: { } nick } && network.Names.Equals(nick, network.Nick));
            if (isOwnStatus || e.Changes.Any(c => c.Kind is ModeKind.Switch or ModeKind.Setting))
            {
                After(1, () => Keep(network.Find(e.Channel)));
            }

            if (isOwnStatus)
            {
                Later(network, e.Channel, null);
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
                Later(where!.Network, where.Name, null);
            }
            else if (where is not null && name == "mode_lock")
            {
                _locked.Remove(where);
                After(1, () => Keep(where));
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
        (_text("spare_voiced") == "on" ? member.Status.Length > 0 : member.Status.Any(s => s != '+'))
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

    /// <summary>
    /// Looks at someone, or at all, in a moment: AppleCat knows them by then, and another operator
    /// may have been faster.
    /// </summary>
    private void Later(ChatNetwork network, string name, string? nick) => After(RandomNumberGenerator.GetInt32(1, 4), () =>
    {
        if (network.Find(name) is not { } channel || !IsChannel(channel) || !channel.IsIn)
        {
            return;
        }

        Greet(channel, nick);
        if (nick is not null && !network.Names.Equals(nick, network.Nick) && _applecat.Read(_clones, channel) == "on")
        {
            var same = Clones(channel).FirstOrDefault(g => g.Any(p => network.Names.Equals(p.Nick, nick)));
            if (same is not null)
            {
                Tell(channel, $"{nick} has the same address as {Join(same.Where(p => !network.Names.Equals(p.Nick, nick)).Select(p => p.Nick))}");
            }
        }
    });

    private void Greet(Conversation channel, string? nick)
    {
        var own = channel.FindPerson(channel.Network.Nick)?.Status ?? "";
        if (!channel.IsOperator)
        {
            return;
        }

        var rules = channel.Network.Rules;
        var (ops, voices) = (_applecat.Read(_ops, channel), _applecat.Read(_voices, channel));
        var given = new List<(char Mode, string Nick)>();
        foreach (var person in channel.People.Where(p => nick is null || channel.Network.Names.Equals(p.Nick, nick)))
        {
            if (!person.Status.AsSpan().ContainsAny("~&!@") && own.AsSpan().ContainsAny("~&!@") && People.Has(ops, person.Member.User, rules.CaseMapping))
            {
                given.Add(('o', person.Nick));
            }
            else if (person.Status.Length == 0 && People.Has(voices, person.Member.User, rules.CaseMapping))
            {
                given.Add(('v', person.Nick));
            }
        }

        foreach (var some in given.Chunk(Math.Clamp(rules.ModesPerLine, 1, 12)))
        {
            _ = channel.Network.SendAsync("MODE", [channel.Name, "+" + string.Concat(some.Select(s => s.Mode)), .. some.Select(s => s.Nick)]);
        }
    }

    // ---- Modes.

    private static string? WhyNotLock(string text)
    {
        var modes = text.Trim().Split(' ')[0];
        return modes.Length == 0 || (modes[0] is '+' or '-' && modes.Any(char.IsAsciiLetter) && modes.All(c => c is '+' or '-' || char.IsAsciiLetter(c)))
            ? null : "Modes begin with + or -, such as +nt-s, and their values follow after a space";
    }

    /// <summary>Puts back what differs from the modes that the user wants kept.</summary>
    private void Keep(Conversation? channel)
    {
        if (channel is null || !IsChannel(channel) || !channel.IsIn || !channel.IsOperator || _applecat.Read(_lock, channel).Trim() is not { Length: > 0 } wanted)
        {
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
            .Where(c => c.IsAdded ? !channel.HasMode(c.Mode) || (c.Value is not null && channel.ModeValue(c.Mode) != c.Value) : channel.HasMode(c.Mode))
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
                on => on == "on" ? $"{c.Conversation.Name} is protected{(c.Conversation.IsOperator ? "" : ". You need op there for it to do anything")}" : $"{c.Conversation.Name} isn't protected");
        }, (_, words) => words.Count == 1 ? ["on", "off", "settings"] : null);
        AddList("autoop", "op", _ops);
        AddList("autovoice", "voice", _voices);
        _applecat.AddCommand("modelock", "[MODES or off]", "Keeps the modes of the open channel as you say, such as +nt-s, or tells which are kept", c =>
            Set(c, _lock, c.Rest.Length == 0 ? null : c.Rest.Equals("off", StringComparison.OrdinalIgnoreCase) ? "" : c.Rest,
                modes => modes.Length == 0 ? $"No modes are locked in {c.Conversation.Name}" : $"{c.Conversation.Name} keeps {modes}{(c.Conversation.IsOperator ? "" : " once you have op")}"),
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
            _applecat.AddAction(new ExtensionAction(name, title, t => _ = ChangeList(t.Conversation!, setting, t.Nick, adds: !IsListed(t, setting)))
            {
                Place = ActionPlace.Nick,
                Group = "Channel guard",
                IsFor = t => IsForChannel(t) && t.Nick.Length > 0,
                IsOn = t => IsListed(t, setting),
            });
        }
    }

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
                return Task.FromResult(ChangeList(c.Conversation, setting, who, verb.Equals("add", StringComparison.OrdinalIgnoreCase)));
            }

            var listed = People.Read(_applecat.Read(setting, c.Conversation));
            c.App.Announcer.Answer(words.Length > 0 ? $"Usage: /{command} add NICK, or /{command} remove ACCOUNT"
                : listed.Count == 0 ? $"Nobody gets {what} by themselves in {c.Conversation.Name}" : $"{what} in {c.Conversation.Name} for: {Join(listed)}");
            return Task.FromResult(words.Length == 0);
        },
        (where, words) => words.Count == 1 ? ["add", "remove"] : words.Count > 2 ? null
            : words[1].Equals("remove", StringComparison.OrdinalIgnoreCase) ? People.Read(_applecat.Read(setting, where)) : where.People.Select(p => p.Nick));

    private bool ChangeList(Conversation channel, ExtensionSetting setting, string who, bool adds)
    {
        var listed = People.Read(_applecat.Read(setting, channel)).ToList();
        var user = channel.FindPerson(who)?.Member.User;
        var entry = who.AsSpan().ContainsAny("!@*?") ? who : user?.Account ?? who;
        string answer;
        var isDone = false;
        if (!adds)
        {
            isDone = listed.RemoveAll(l => l.Equals(who, StringComparison.OrdinalIgnoreCase) || l.Equals(entry, StringComparison.OrdinalIgnoreCase)) > 0;
            answer = isDone ? $"Removed {entry}" : $"{who} isn't on the list by that name";
        }
        else if (user is not null && string.IsNullOrEmpty(user.Account) && entry == who)
        {
            // The nick may belong to anyone tomorrow.
            answer = $"{who} isn't logged in to an account, so nobody could tell who it is next time. "
                + (user.Host is { Length: > 0 } host ? $"A mask works, such as *!*@{host}" : "A mask works, such as *!*@example.org");
        }
        else if (listed.Contains(entry, StringComparer.OrdinalIgnoreCase))
        {
            (answer, isDone) = ($"{entry} is on the list already", true);
        }
        else
        {
            listed.Add(entry);
            isDone = true;
            answer = entry.Equals(who, StringComparison.OrdinalIgnoreCase) ? $"Added {entry}" : $"Added {who}, by the account {entry}";
        }

        if (isDone && _applecat.Change(setting, channel, string.Join('\n', listed)) is { } wrong)
        {
            (answer, isDone) = (wrong, false);
        }

        _applecat.App.Announcer.Answer(answer);
        return isDone;
    }
}
