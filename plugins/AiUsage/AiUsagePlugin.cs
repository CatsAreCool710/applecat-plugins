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
using System.Diagnostics;
using System.Globalization;
using AppleCat.Core;
using AppleCat.Core.Extensions;

namespace AiUsage;

/// <summary>
/// Tells how much of an AI tool the user has used, when they ask for it. What they say to the tool,
/// and which folders it works in, is never kept nor told.
/// </summary>
public sealed class AiUsagePlugin : IPlugin
{
    private const string Announcing = "Announcing";
    private static readonly TimeSpan _step = TimeSpan.FromSeconds(30);

    /// <summary>The tool is in use when it answered this lately. It is no longer than the shortest time between two announcements, so that none is about the same use.</summary>
    private static readonly TimeSpan _lately = TimeSpan.FromMinutes(10);
    private static readonly ImmutableArray<(string Name, string Value)> _presets =
    [
        ("Tool, model, limits and tokens", "/me is using $aiagent[ with $aimodel][, $aiusage][, $aitokens tokens today]"),
        ("Tool and limits", "/me is using $aiagent[, $aiusage]"),
        ("Limits, and when they start again", "/me is using $aiagent[, $aiusage][, which starts again in $aireset]"),
        ("Tool and tokens", "/me is using $aiagent[, $aitokens tokens today]"),
        ("Tool and model", "/me is using $aiagent[ with $aimodel]"),
        ("Tool, model, effort and context", "/me is using $aiagent[ with $aimodel][ at $aieffort effort][, with its context at $aicontext]"),
        ("Tool, answers, tokens and what they would cost", "/me is using $aiagent[, $aianswers answers today][, $aitokens tokens][, worth $aicost]"),
        ("Everything", "/me is using $aiagent[ with $aimodel][ at $aieffort effort][, $aiusage][, which starts again in $aireset][, context $aicontext][, $aianswers answers][ and $aitokens tokens today][, worth $aicost]"),
    ];

    private readonly ExtensionSetting _announcing = new("announce", "Announce your AI usage here while you work", "off") { Kind = ExtensionSettingKind.Switch };
    private readonly ImmutableArray<IAgent> _agents = [Codex.OfUser(), ClaudeCode.OfUser()];
    private readonly Lock _reading = new();

    /// <summary>Where it was announced, and when.</summary>
    private readonly Dictionary<string, DateTimeOffset> _told = new(StringComparer.OrdinalIgnoreCase);
    private Func<Conversation, string> _isAnnounced = static _ => "off";
    private Func<string> _every = static () => "60";
    private Func<string> _agent = static () => "auto";
    private volatile IReadOnlyList<(IAgent Agent, Usage Usage)> _known = [];
    private volatile HashSet<string> _open = [];
    private bool _isWatching;

    /// <summary>How long the variables go without a new look at the files, for messages and scripts that have them.</summary>
    private static readonly TimeSpan _readEvery = TimeSpan.FromMinutes(5);
    private DateTimeOffset _readAt;

    /// <summary>The tool that a command is about, instead of the one in the settings.</summary>
    private readonly AsyncLocal<string?> _chosen = new();

    public void Start(Extension applecat)
    {
        ArgumentNullException.ThrowIfNull(applecat);
        applecat.Title = "AI usage";
        var format = applecat.AddSetting(new ExtensionSetting("format", "What /aiusage says", _presets[0].Value)
        {
            HasVariables = true,
            Presets = _presets,
            WhyNot = static text => string.IsNullOrWhiteSpace(text) ? "type something, such as /me is using $aiagent" : null,
        });
        _agent = applecat.AddSetting(new ExtensionSetting("tool", "Which AI tool to tell about", "auto")
        {
            Kind = ExtensionSettingKind.Choice,
            Choices = ["auto", .. _agents.Select(a => a.Id)],
            ChoiceLabels = ["Whichever is open", .. _agents.Select(a => a.Name)],
        });
        _isAnnounced = applecat.AddConversationSetting(_announcing);
        _every = applecat.AddSetting(new ExtensionSetting("announce_every", "Announce at most once every (minutes)", "60") { Kind = ExtensionSettingKind.Number, Least = 10, Most = 1440, Tab = Announcing });

        void Add(string name, string about, Func<Usage, string> read) => applecat.AddVariable(name, about, () => Now() is { } usage ? read(usage) : "");
        Add("aiagent", "the AI tool that is open, such as Codex or Claude Code. Without one, all of these are empty", u => u.Agent);
        Add("aimodel", "the model that it used", u => u.Model);
        Add("aiusage", "how much of its limits you have used, such as 49% of this week's limit", u => Words.Of(u.Limits));
        Add("aileft", "how much of its limits you have left, such as 51% of this week's limit", u => Words.Left(u.Limits));
        Add("aireset", "how long it is until the first of these limits starts again, such as 5 days", u => u.Limits is [{ Resets: { } resets }, ..] ? Words.Of(resets - applecat.App.Clock.GetUtcNow()) : "");
        Add("aitokens", "how many tokens it read and wrote today, such as 1.2M, without what it read again", u => Words.Of(u.Today.Tokens));
        Add("airead", "how many tokens it read today for the first time", u => Words.Of(u.Today.Read));
        Add("aiwritten", "how many tokens it wrote today", u => Words.Of(u.Today.Written));
        Add("aithinking", "how many of those were thinking", u => Words.Of(u.Today.Thinking));
        Add("airepeated", "how many tokens it read again today", u => Words.Of(u.Today.Repeated));
        Add("aieffort", "how hard the model was told to think, such as high", u => u.Effort);
        Add("aicontext", "how full its context is in your last conversation, such as 46% of 1M", Words.Context);
        Add("aianswers", "how many answers it gave today, with those of its helpers", u => Words.Number(u.Answers));
        Add("aichats", "in how many conversations you used it today", u => Words.Number(u.Conversations));
        Add("aicost", "what today would cost if you paid by use instead of a plan, such as $12.40. Only Claude Code keeps the prices", u => Words.Cost(u.Cost));
        Add("aiplan", "the plan that you have, such as Pro", u => u.Plan);

        applecat.AddCommand(
            "aiusage", "[codex or claude, list, auto on, auto off, auto list, or settings] [-me]",
            "Tells this conversation how much you have used the AI tool that you work with. With -me, only you hear it. auto announces it here while you work, and list shows every tool that you use",
            c => RunAsync(c, applecat, format),
            (_, words) => words.Count == 1 ? [.. _agents.Select(a => a.Id), "list", "auto", "settings", "-me"]
                : words[1].Equals("auto", StringComparison.OrdinalIgnoreCase) ? ["on", "off", "list"] : ["-me"]);
        void Offer(string name, string title, string command, Func<ActionTarget, bool> isFor) => applecat.AddAction(
            new ExtensionAction(name, title, t => _ = Commands.DoAsync(applecat.App, t.Conversation!, command)) { Place = ActionPlace.Extras, Group = "AI usage", IsFor = isFor });
        Offer("hear_aiusage", "Hear your AI usage", "/aiusage -me", static t => t.Conversation is not null);
        Offer("tell_aiusage", "Tell your AI usage", "/aiusage", static t => t.Conversation?.IsTalk == true);
        applecat.AddTimer(_step, () => _ = WatchAsync(applecat, format), isRepeated: true);

        // The first time takes longest, so it is done before anyone asks.
        _ = ReadAsync(applecat);
    }

    /// <summary>Reads what is new on another thread.</summary>
    private Task ReadAsync(Extension applecat)
    {
        var now = _readAt = applecat.App.Clock.GetUtcNow();
        return Task.Run(() =>
        {
            lock (_reading)
            {
                _open = _agents.Where(a => IsRunning(a.Program)).Select(a => a.Id).ToHashSet();
                _known = [.. _agents.Select(a => (Agent: a, Usage: a.Read(now))).Where(u => u.Usage is not null).Select(u => (u.Agent, u.Usage!)).OrderByDescending(u => u.Item2.UsedAt)];
            }
        });
    }

    /// <summary>Looks only at the names of the programs that are open. It can stand for them in a test.</summary>
    internal static Func<string, bool> IsRunning { get; set; } = static program =>
    {
        var all = Process.GetProcessesByName(program);
        Array.ForEach(all, p => p.Dispose());
        return all.Length > 0;
    };

    /// <summary>The use of the tool that is wanted, when it is open.</summary>
    private Usage? Now()
    {
        var wanted = _chosen.Value ?? _agent();
        var open = _open;
        return _known.FirstOrDefault(u => open.Contains(u.Agent.Id) && (wanted == "auto" || u.Agent.Id == wanted)).Usage;
    }

    private static bool Answer(CommandCall c, string text, bool isDone)
    {
        c.App.Announcer.Answer(text);
        return isDone;
    }

    private async Task<bool> RunAsync(CommandCall c, Extension applecat, Func<string> format)
    {
        var words = c.Rest.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var isOnlyMe = words.Contains("-me");
        words = [.. words.Where(w => w != "-me")];
        switch (words)
        {
            case ["settings"]:
                applecat.OpenSettings();
                return true;
            case ["list"]:
                await ReadAsync(applecat);
                return List(c);
            case ["auto", "list"]:
                var on = applecat.App.Conversations.Where(w => w.IsTalk && _isAnnounced(w) == "on").ToList();
                on.ForEach(w => c.Show(NameOf(w)));
                return Answer(c, on.Count switch { 0 => "Your AI usage is announced nowhere", 1 => "Your AI usage is announced in 1 place", var count => $"Your AI usage is announced in {count} places" }, true);
            case ["auto"] or ["auto", "on" or "off"]:
                return Auto(c, applecat, words.ElementAtOrDefault(1));
            case [] or [_] when words.Length == 0 || _agents.Any(a => a.Id == words[0]):
                await ReadAsync(applecat);
                _chosen.Value = words.FirstOrDefault();
                if (Now() is null)
                {
                    // Nothing goes to the conversation then.
                    var wanted = _agents.FirstOrDefault(a => a.Id == (_chosen.Value ?? _agent()));
                    return Answer(c, wanted is null ? _open.Count == 0 ? $"Neither {string.Join(" nor ", _agents.Select(a => a.Name))} is open" : "The AI tool that is open wasn't used in the last 7 days"
                        : _open.Contains(wanted.Id) ? $"{wanted.Name} wasn't used in the last 7 days" : $"{wanted.Name} isn't open", false);
                }

                // What it says is filled in here, so that the choice of a tool holds for it.
                return await applecat.App.TellAsync(c.Conversation, format(), isOnlyMe);
            default:
                return Answer(c, $"/aiusage doesn't know {c.Rest}. Usage: /aiusage [codex or claude, list, auto on, auto off, auto list, or settings] [-me]", false);
        }
    }

    private bool List(CommandCall c)
    {
        var now = c.App.Clock.GetUtcNow();
        foreach (var (agent, usage) in _known)
        {
            string[] parts =
            [
                usage.Model, usage.Effort.Length > 0 ? $"{usage.Effort} effort" : "", Words.Of(usage.Limits), usage.Limits is [{ Resets: { } resets }, ..] ? $"starts again in {Words.Of(resets - now)}" : "",
                Words.Context(usage) is { Length: > 0 } context ? $"context {context}" : "",
                usage.Today.Tokens > 0 ? $"{Words.Of(usage.Today.Tokens)} tokens in {usage.Answers} answer{(usage.Answers == 1 ? "" : "s")} today" : "nothing today",
                Words.Cost(usage.Cost) is { Length: > 0 } cost ? $"worth {cost}" : "", usage.Plan.Length > 0 ? $"{usage.Plan} plan" : "",
                now - usage.UsedAt < TimeSpan.FromMinutes(1) ? "used just now" : $"last used {Words.Of(now - usage.UsedAt)} ago",
            ];
            c.Show($"{agent.Name}: {string.Join(", ", parts.Where(p => p.Length > 0))}");
            if (agent is ClaudeCode && usage.Limits.Count == 0)
            {
                c.Show("Claude Code hasn't written down your limits lately. It does when you type /usage in its terminal version, or all the time through its status line, which the plugin's README explains");
            }
        }

        return Answer(c, _known.Count switch { 0 => "No AI tool that this plugin knows was used in the last 7 days", 1 => "1 AI tool listed", var count => $"{count} AI tools listed" }, _known.Count > 0);
    }

    // ---- Announcing it, where the user wants that.

    private static string NameOf(Conversation where) => $"{where.Network.Title}/{where.Name}";

    private bool Auto(CommandCall c, Extension applecat, string? how)
    {
        var where = c.Conversation;
        if (where.Kind is not (ConversationKind.Channel or ConversationKind.Chat))
        {
            return Answer(c, "Your AI usage can be announced in a channel or private chat", false);
        }

        var isWanted = how is null ? _isAnnounced(where) != "on" : how == "on";
        return applecat.Change(_announcing, where, isWanted ? "on" : "off") is { } problem ? Answer(c, problem, false)
            : Answer(c, isWanted ? $"Your AI usage is announced in {where.Title} while you work, at most every {_every()} minutes" : $"Your AI usage is not announced in {where.Title}", true);
    }

    /// <summary>Announces it where it is time to, and only while the tool is used.</summary>
    private async Task WatchAsync(Extension applecat, Func<string> format)
    {
        List<Conversation> Due()
        {
            var now = applecat.App.Clock.GetUtcNow();
            var every = TimeSpan.FromMinutes(int.Parse(_every(), CultureInfo.InvariantCulture));
            return Now() is { } usage && now - usage.UsedAt < _lately
                ? [.. applecat.App.Conversations.Where(c => c.IsTalk && _isAnnounced(c) == "on" && c.Network.IsConnected && (c.Kind != ConversationKind.Channel || c.IsIn)
                    && (!_told.TryGetValue(NameOf(c), out var before) || now - before >= every))] : [];
        }

        var isAnnouncedAnywhere = applecat.App.Conversations.Any(c => c.IsTalk && _isAnnounced(c) == "on");
        if (_isWatching || (!isAnnouncedAnywhere && applecat.App.Clock.GetUtcNow() - _readAt < _readEvery))
        {
            return;
        }

        _isWatching = true;
        try
        {
            await ReadAsync(applecat);
            if (!isAnnouncedAnywhere || Due().Count == 0)
            {
                return;
            }

            foreach (var where in Due())
            {
                _told[NameOf(where)] = applecat.App.Clock.GetUtcNow();
                _ = applecat.App.TellAsync(where, format());
            }
        }
        finally
        {
            _isWatching = false;
        }
    }
}
