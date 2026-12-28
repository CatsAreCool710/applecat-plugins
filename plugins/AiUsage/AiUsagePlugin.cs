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
    private const string Numbers = "Numbers";
    private static readonly TimeSpan _step = TimeSpan.FromSeconds(30);

    /// <summary>The tool is in use when it answered this lately. It is no longer than the shortest time between two announcements, so that none is about the same use.</summary>
    private static readonly TimeSpan _lately = TimeSpan.FromMinutes(10);
    private static readonly ImmutableArray<(string Name, string Value)> _presets =
    [
        ("App, model, limits and tokens", "/me is using $agent[ with $model][, $usage][, $tokens tokens today]"),
        ("App and model", "/me is using $agent[ with $model]"),
        ("App, model, effort and context", "/me is using $agent[ with $model][ at $effort effort][, with its context at $context]"),
        ("App and limits", "/me is using $agent[, $usage]"),
        ("Limits, and when they start again", "/me is using $agent[, $usage][, which starts again in $reset]"),
        ("What is left of the limits", "/me is using $agent[, with $left left]"),
        ("App and tokens", "/me is using $agent[, $tokens tokens today]"),
        ("Tokens in detail", "/me is using $agent[, $read tokens read today][, $written written][, $thinking of them thinking][, $repeated read again]"),
        ("The work of today", "/me worked with $agent today[ for $time][ in $chats][, $answers][, $tools]"),
        ("Answers, tokens and what they would cost", "/me is using $agent[, $answers today][, $tokens tokens][, worth $cost]"),
        ("Every AI app used today", "/me used $all today"),
        ("Everything", "/me is using $agent[ $version][ on the plan $plan][ with $model][ at $effort effort][, $usage][, $left left][, the hourly limit starts again in $hoursreset][, the weekly one in $weekreset][, context $context]"
            + "[, $chattokens tokens in this conversation][, today $tokens tokens][, $read read][, $written written][, $thinking of them thinking][, $repeated read again][, $cached of all reading][, $answers][, $helpers from helpers]"
            + "[, in $chats][, $time of work][, $tools][, $searches][, conversations made shorter $shortened][, models $models][, worth $cost][, last used $last ago][, all AI apps today: $all]"),
    ];

    /// <summary>Something to tell of a tool.</summary>
    /// <param name="Name">What the user types for it, and its variable.</param>
    /// <param name="IsPrivate">It says something about the user, and not only about the work.</param>
    private sealed record Part(string Name, string Title, string About, Func<Usage, string> Read, bool IsPrivate = false);

    /// <summary>Those that are empty when the limits aren't known.</summary>
    private static readonly string[] _limitParts = ["usage", "left", "reset", "hours", "hoursreset", "week", "weekreset"];

    private const string NoClaudeLimits = "Claude Code hasn't written down your limits lately. It does when you type /usage in its terminal version, and in the Claude app it never does. /aiusage claude tokens tells how much you used today";

    private readonly List<Part> _parts = [];
    private Func<string> _which = static () => "all";
    private Func<string> _numbers = static () => "short";
    private Func<string> _repeated = static () => "off";
    private Func<string> _helpers = static () => "on";
    private Func<string> _warnAt = static () => "0";
    private Func<string> _tellsDone = static () => "off";
    private Func<string> _doneAfter = static () => "30";
    private readonly ExtensionSetting _tellingDone = new("tell_done", "Tell me when an AI app is done or needs my answer", "off") { Kind = ExtensionSettingKind.Switch };

    /// <summary>How often it is looked for whether one is done, and how old that can be to still be news.</summary>
    private static readonly TimeSpan _look = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _news = TimeSpan.FromMinutes(2);

    /// <summary>What the user was told of, and since when they want to be. A conversation that goes on from another has a copy of what was in that one.</summary>
    private readonly HashSet<(string Agent, Doing Doing, DateTimeOffset At)> _heard = [];
    private DateTimeOffset _heardSince;
    private volatile IReadOnlyList<(IAgent Agent, Work Work)> _works = [];
    private bool _isLooking;

    /// <summary>The limits that the user was told of, until they start again, and when that is.</summary>
    private readonly Dictionary<(string Tool, string Limit), DateTimeOffset?> _warned = [];

    /// <summary>When a limit starts again is told a little differently each time. Only what is further apart is another time.</summary>
    private static readonly TimeSpan _sameReset = TimeSpan.FromHours(1);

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
    private bool _isOver;

    /// <summary>How long the variables go without a new look at the files, for messages and scripts that have them.</summary>
    private static readonly TimeSpan _readEvery = TimeSpan.FromMinutes(5);
    private DateTimeOffset _readAt;

    /// <summary>The tool that a command is about, instead of the one in the settings.</summary>
    private readonly AsyncLocal<string?> _chosen = new();

    public void Start(Extension applecat)
    {
        ArgumentNullException.ThrowIfNull(applecat);
        applecat.Title = "AI usage";
        applecat.OnUnload(() => _isOver = true);
        var format = applecat.AddSetting(new ExtensionSetting("format", "What /aiusage says", _presets[0].Value)
        {
            HasVariables = true,
            Presets = _presets,
            WhyNot = static text => string.IsNullOrWhiteSpace(text) ? "type something, such as /me is using $agent" : null,
        });
        _agent = applecat.AddSetting(new ExtensionSetting("tool", "Which AI app to tell about", "auto")
        {
            Kind = ExtensionSettingKind.Choice,
            Choices = ["auto", .. _agents.Select(a => a.Id)],
            ChoiceLabels = ["Whichever is open", .. _agents.Select(a => a.Name)],
        });
        _isAnnounced = applecat.AddConversationSetting(_announcing);
        _every = applecat.AddSetting(new ExtensionSetting("announce_every", "Announce at most once every (minutes)", "60") { Kind = ExtensionSettingKind.Number, Least = 10, Most = 1440, Tab = Announcing });

        _which = applecat.AddSetting(new ExtensionSetting("limits", "Limits to tell", "all")
        {
            Kind = ExtensionSettingKind.Choice,
            Choices = ["all", "fullest", "next"],
            ChoiceLabels = ["All of them", "Only the one that is used most", "Only the one that starts again first"],
            Tab = Numbers,
        });
        _numbers = applecat.AddSetting(new ExtensionSetting("numbers", "Tokens are written", "short")
        {
            Kind = ExtensionSettingKind.Choice,
            Choices = ["short", "full"],
            ChoiceLabels = ["Short, such as 12.4K", "In full, such as 12,430"],
            Tab = Numbers,
        });
        _repeated = applecat.AddSetting(new ExtensionSetting("count_repeated", "Count what it read again in the tokens of today", "off") { Kind = ExtensionSettingKind.Switch, Tab = Numbers });
        _helpers = applecat.AddSetting(new ExtensionSetting("count_helpers", "Count the helpers that an AI app starts by itself", "on") { Kind = ExtensionSettingKind.Switch, Tab = Numbers });
        _warnAt = applecat.AddSetting(new ExtensionSetting("warn_at", "Tell me when I have used this much of a limit (percent, 0 for never)", "0") { Kind = ExtensionSettingKind.Number, Most = 100 });
        _tellsDone = applecat.AddSetting(_tellingDone);
        _doneAfter = applecat.AddSetting(new ExtensionSetting("done_after", "Tell that it is done only when it took at least (seconds)", "30") { Kind = ExtensionSettingKind.Number, Most = 3600 });
        _heardSince = applecat.App.Clock.GetUtcNow();

        applecat.AddVariable("agent", "the AI app that is open, such as Codex or Claude Code. Without one, all of these are empty", () => Now()?.Agent ?? "");
        applecat.AddVariable("all", "every AI app that you used today, with its tokens, such as Codex (581K tokens) and Claude Code (79.4M tokens)",
            () => _open.Count == 0 ? "" : string.Join(" and ", _known.Where(u => TokensOf(u.Usage) > 0).Select(u => $"{u.Agent.Name} ({Write(TokensOf(u.Usage))} tokens)")));
        foreach (var part in Parts(applecat))
        {
            _parts.Add(part);
            applecat.AddVariable(part.Name, part.About, () => Now() is { } usage ? part.Read(usage) : "");
        }

        applecat.OfferStatus("Your AI usage", "$agent[: $usage]", TimeSpan.FromMinutes(1), async fill =>
        {
            await ReadAsync(applecat);
            return Now() is null ? null : fill();
        },
        [
            ("App and limits", "$agent[: $usage]"),
            ("App and what is left", "$agent[: $left left]"),
            ("App and context", "$agent[: context $context]"),
            ("App and tokens", "$agent[: $tokens tokens today]"),
        ]);
        applecat.AddCommand(
            "aiusage", "[codex or claude] [PART…, parts, list, auto on, auto off, auto list, done, done on, done off, or settings] [-me]",
            "Tells this channel or chat how much you have used the AI app that you work with, or only some parts of it, such as context. With -me, only you get it. parts shows every part, list shows every AI app that you use, auto announces it here while you work, and done tells only you whether it is done, or with on, each time that it is",
            c => RunAsync(c, applecat, format),
            (_, words) => words.Count > 1 && words[1].Equals("auto", StringComparison.OrdinalIgnoreCase) ? words.Count == 2 ? ["on", "off", "list"] : null
                : words.Count > 1 && words[1].Equals("done", StringComparison.OrdinalIgnoreCase) ? words.Count == 2 ? ["on", "off"] : null
                : [.. words.Count == 1 ? [.. _agents.Select(a => a.Id), "list", "auto", "done", "settings"] : Array.Empty<string>(), "parts", .. _parts.Select(p => p.Name), "-me"]);
        void Offer(string name, string title, string command, Func<ActionTarget, bool> isFor) => applecat.AddAction(
            new ExtensionAction(name, title, t => _ = Commands.DoAsync(applecat.App, t.Conversation!, command)) { Place = ActionPlace.Extras, Group = "AI usage", IsFor = isFor });
        Offer("hear_aiusage", "Hear your AI usage", "/aiusage -me", static t => t.Conversation is not null);
        Offer("tell_aiusage", "Tell your AI usage", "/aiusage", static t => t.Conversation?.IsTalk == true);
        Offer("aiusage_done", "Hear whether your AI app is done", "/aiusage done", static t => t.Conversation is not null);
        applecat.AddTimer(_step, () => _ = WatchAsync(applecat, format), isRepeated: true);
        applecat.AddTimer(_look, () => _ = LookAsync(applecat), isRepeated: true);

        // The first time takes longest, so it is done before anyone asks.
        _ = ReadAsync(applecat);
    }

    private Share TodayOf(Usage usage) => _helpers() == "on" ? usage.Today : usage.Own;

    private long TokensOf(Usage usage) => TokensOf(TodayOf(usage).Count);

    private long TokensOf(Count count) => _repeated() == "on" ? count.Tokens + count.Repeated : count.Tokens;

    private string Write(long tokens) => _numbers() == "full" ? Words.Full(tokens) : Words.Of(tokens);

    /// <summary>Those that the user wants to tell.</summary>
    private IReadOnlyList<Limit> LimitsOf(Usage usage) => usage.Limits.Count < 2 ? usage.Limits : _which() switch
    {
        "fullest" => [usage.Limits.MaxBy(l => l.Percent)!],
        "next" => [usage.Limits[0]],
        _ => usage.Limits,
    };

    private IEnumerable<Part> Parts(Extension applecat)
    {
        string Until(DateTimeOffset? resets) => resets is { } at ? Words.Of(at - applecat.App.Clock.GetUtcNow()) : "";
        static Limit? Find(Usage usage, bool isShort) => isShort ? usage.Limits.Where(l => l.Length < TimeSpan.FromDays(1)).MaxBy(l => l.Length)
            : usage.Limits.Where(l => l.Length >= TimeSpan.FromDays(1)).MinBy(l => (l.Length - TimeSpan.FromDays(7)).Duration());
        return
        [
            new("model", "Model", "the model that it used", u => u.Model),
            new("models", "Models today", "every model that answered today, with those of helpers", u => string.Join(", ", u.Models)),
            new("effort", "Effort", "how hard the model was told to think, such as high", u => u.Effort),
            new("usage", "Limits used", "how much of its limits you have used, such as 49% of this week's limit", u => Words.Of(LimitsOf(u))),
            new("left", "Limits left", "how much of its limits you have left, such as 51% of this week's limit", u => Words.Left(LimitsOf(u))),
            new("reset", "Starts again in", "how long it is until the first of these limits starts again, such as 5 days", u => LimitsOf(u) is [var first, ..] ? Until(first.Resets) : ""),
            new("hours", "Hourly limit", "how much of the limit of a few hours you have used, such as 12%", u => Find(u, isShort: true) is { } limit ? Words.Percent(limit.Percent) : ""),
            new("hoursreset", "Hourly limit starts again in", "how long it is until the limit of a few hours starts again", u => Until(Find(u, isShort: true)?.Resets)),
            new("week", "Weekly limit", "how much of the limit of days, a week or a month you have used, such as 49%", u => Find(u, isShort: false) is { } limit ? Words.Percent(limit.Percent) : ""),
            new("weekreset", "Weekly limit starts again in", "how long it is until the limit of days, a week or a month starts again", u => Until(Find(u, isShort: false)?.Resets)),
            new("context", "Context", "how full its context is in your last conversation, such as 46% of 1M", Words.Context),
            new("contexttokens", "Tokens in the context", "how many tokens your last conversation has in it now", u => Write(u.Context)),
            new("tokens", "Tokens today", "how many tokens it read and wrote today, such as 1.2M", u => Write(TokensOf(u))),
            new("chattokens", "Tokens of this conversation", "how many of them your last conversation took", u => Write(TokensOf(u.Conversation))),
            new("read", "Tokens read", "how many tokens it read today for the first time", u => Write(TodayOf(u).Count.Read)),
            new("written", "Tokens written", "how many tokens it wrote today", u => Write(TodayOf(u).Count.Written)),
            new("thinking", "Tokens of thinking", "how many of those were thinking", u => Write(TodayOf(u).Count.Thinking)),
            new("repeated", "Tokens read again", "how many tokens it read again today, which count for much less", u => Write(TodayOf(u).Count.Repeated)),
            new("cached", "Read from what it kept", "how much of all that it read was read again, such as 95%", u => TodayOf(u).Count is { Repeated: > 0 } count ? Words.Percent(100.0 * count.Repeated / (count.Repeated + count.Read)) : ""),
            new("answers", "Answers today", "how many answers it gave today, such as 20 answers", u => Words.Count(TodayOf(u).Answers, "answer")),
            new("helpers", "Answers of helpers", "how many answers the helpers that it started gave today, such as 5 answers", u => Words.Count(u.Helpers.Answers, "answer")),
            new("chats", "Conversations today", "in how many conversations you used it today, such as 3 conversations", u => Words.Count(u.Conversations, "conversation")),
            new("time", "Time worked today", "how long it worked today, without breaks of over 5 minutes, such as 2 hours 5 minutes", u => Words.Time(u.Worked)),
            new("tools", "Tools used today", "how often it ran a command, read a file or used another tool today, such as 40 tools used", u => Words.Count(u.Tools, "tool") is { Length: > 0 } tools ? tools + " used" : ""),
            new("searches", "Web searches today", "how often it searched the web today, such as 2 searches", u => u.Searches == 1 ? "1 search" : u.Searches > 1 ? $"{u.Searches} searches" : ""),
            new("shortened", "Conversations made shorter", "how often a conversation got too long today and was made shorter, such as 3 times", u => Words.Count(u.Shortened, "time")),
            new("cost", "Would cost", "what today would cost if you paid by use instead of a plan, such as $12.40. Only Claude Code keeps the prices", u => Words.Cost(TodayOf(u).Cost), IsPrivate: true),
            new("plan", "Plan", "the plan that you have, such as Pro", u => u.Plan, IsPrivate: true),
            new("version", "Version", "the version of the app", u => u.Version),
            new("last", "Last used", "how long ago it answered last, such as 5 minutes", u => Words.Of(applecat.App.Clock.GetUtcNow() - u.UsedAt)),
        ];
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
                _works = [.. _agents.SelectMany(a => a.Works.Select(w => (a, w)))];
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
        var words = c.Rest.ToLowerInvariant().Split([' ', '\t', '\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries);

        // This decides who gets the answer, so it counts beside a comma too.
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
            case ["done"]:
                await ReadAsync(applecat);
                return Tell(c);
            case ["done", "on" or "off"]:
                return applecat.Change(_tellingDone, words[1]) is { } problem ? Answer(c, problem, false)
                    : Answer(c, words[1] == "on" ? $"You are told when an AI app needs your answer, or is done{(After > TimeSpan.Zero ? $" after {InFull(After)} or more" : "")}" : "You aren't told any more when an AI app is done", true);
            case ["auto", "list"]:
                var on = applecat.App.Conversations.Where(w => w.IsTalk && _isAnnounced(w) == "on").ToList();
                on.ForEach(w => c.Show(NameOf(w)));
                return Answer(c, on.Count switch { 0 => "Your AI usage is announced nowhere", 1 => "Your AI usage is announced in 1 place", var count => $"Your AI usage is announced in {count} places" }, true);
            case ["auto"] or ["auto", "on" or "off"]:
                return Auto(c, applecat, words.ElementAtOrDefault(1));
            default:
                return await TellAsync(c, applecat, format, words, isOnlyMe);
        }
    }

    /// <summary>Tells of one tool, all that the format says or only some parts.</summary>
    private async Task<bool> TellAsync(CommandCall c, Extension applecat, Func<string> format, string[] words, bool isOnlyMe)
    {
        var agent = _agents.FirstOrDefault(a => words.Length > 0 && a.Id == words[0]);
        var names = (agent is null ? words : words[1..]).Select(w => w.Trim('$')).Where(w => w.Length > 0).ToList();
        var isAll = names is ["parts"];
        var parts = isAll ? _parts : names.Select(n => _parts.Find(p => p.Name == n)).OfType<Part>().ToList();
        if (!isAll && parts.Count < names.Count)
        {
            return Answer(c, $"There is no part {names.First(n => !_parts.Exists(p => p.Name == n))}. /aiusage parts has them all", false);
        }

        await ReadAsync(applecat);
        if (_isOver)
        {
            return false;
        }

        _chosen.Value = agent?.Id;
        if (Now() is not { } usage)
        {
            // Nothing goes to the conversation then.
            var wanted = _agents.FirstOrDefault(a => a.Id == (_chosen.Value ?? _agent()));
            return Answer(c, wanted is null ? _open.Count == 0 ? $"Neither {string.Join(" nor ", _agents.Select(a => a.Name))} is open" : "The AI app that is open wasn't used in the last 7 days"
                : _open.Contains(wanted.Id) ? $"{wanted.Name} wasn't used in the last 7 days" : $"{wanted.Name} isn't open", false);
        }

        if (isAll)
        {
            foreach (var part in parts)
            {
                c.Show($"{part.Name}, {part.Title}: {(part.Read(usage) is { Length: > 0 } value ? value : "unknown")}{(part.IsPrivate ? " (says something about you)" : "")}");
            }

            return Answer(c, $"{parts.Count} parts of {usage.Agent} listed", true);
        }

        if (parts.Count == 0)
        {
            // What it says is filled in here, so that the choice of a tool holds for it.
            return await applecat.TellAsync(c.Conversation, format(), isOnlyMe);
        }

        var told = parts.Select(p => (p.Title, Value: p.Read(usage))).Where(p => p.Value.Length > 0).Select(p => $"{p.Title}: {p.Value}").ToList();

        // A $ in it is only text.
        return told.Count == 0 ? Answer(c, usage.Limits.Count == 0 && _agents.Any(a => a.Id == "claude" && a.Name == usage.Agent) && parts.Exists(p => _limitParts.Contains(p.Name)) ? NoClaudeLimits : $"{usage.Agent} doesn't tell that", false)
            : await applecat.TellAsync(c.Conversation, $"{usage.Agent}. {string.Join(", ", told)}".Replace("$", "$$", StringComparison.Ordinal), isOnlyMe);
    }

    /// <summary>Tells the user, and nobody else, when a limit gets full.</summary>
    private void Warn(ChatApp app)
    {
        if (int.Parse(_warnAt(), CultureInfo.InvariantCulture) is not (> 0 and var most))
        {
            return;
        }

        foreach (var (agent, usage) in _known)
        {
            foreach (var limit in usage.Limits.Where(l => IsNews(_warned, agent.Id, l, most)))
            {
                var text = $"{agent.Name}: you have used {Words.Percent(limit.Percent)} of {limit.Name}{(limit.Resets is { } resets ? $". It starts again in {Words.Of(resets - app.Clock.GetUtcNow())}" : "")}";
                app.Current?.Network.Print(app.Current, LineKind.Info, Levels.ClientCrap, text);
                app.Announcer.Hint(text);
            }
        }
    }

    private static string InFull(TimeSpan time) => Phrases.Duration(TimeSpan.FromSeconds(Math.Max(1, Math.Round(time.TotalSeconds))));

    private TimeSpan After => TimeSpan.FromSeconds(int.Parse(_doneAfter(), CultureInfo.InvariantCulture));

    /// <summary>Tells what each conversation does that something happened in lately.</summary>
    private bool Tell(CommandCall c)
    {
        var now = c.App.Clock.GetUtcNow();
        string Of(IAgent agent, Work work) => agent.Name + work.Doing switch
        {
            Doing.Working => $" has worked for {InFull(now - work.Began)}",
            Doing.Asking => $" has needed your answer for {InFull(now - work.At)}",
            var how => $"{(how == Doing.Failed ? " stopped with a problem" : " was done")} {(now - work.At < TimeSpan.FromMinutes(1) ? "just now" : $"{Words.Of(now - work.At)} ago")}, after {InFull(work.Took)}",
        };
        var all = _works.Where(w => w.Work.Doing != Doing.Nothing && now - w.Work.At < Works.Longest).OrderByDescending(w => w.Work.At).DistinctBy(w => (w.Agent.Id, w.Work)).ToList();
        return all.Count == 0 ? Answer(c, "No AI app did anything in the last hour", false) : Answer(c, string.Join(". ", all.Select(w => Of(w.Agent, w.Work))), true);
    }

    /// <summary>Looks whether one is done, while the user wants to be told.</summary>
    private async Task LookAsync(Extension applecat)
    {
        var app = applecat.App;
        if (_tellsDone() != "on")
        {
            // What happens until it is turned on is no news then.
            _heardSince = app.Clock.GetUtcNow();
            _heard.Clear();
            return;
        }

        if (_isLooking)
        {
            return;
        }

        _isLooking = true;
        try
        {
            await ReadAsync(applecat);
            if (!_isOver && _tellsDone() == "on")
            {
                // This was a look at the limits too, and the next one is only minutes after the last of any kind.
                Warn(app);
                TellDone(app);
            }
        }
        finally
        {
            _isLooking = false;
        }
    }

    /// <summary>Tells the user, and nobody else, what is done or needs their answer.</summary>
    private void TellDone(ChatApp app)
    {
        var now = app.Clock.GetUtcNow();
        _heard.RemoveWhere(h => now - h.At > _news);
        foreach (var (agent, work) in _works.OrderBy(w => w.Work.At))
        {
            if (work.At <= _heardSince || now - work.At > _news || work.Doing is Doing.Nothing or Doing.Working || (work.Doing != Doing.Asking && work.Took < After)
                || !_heard.Add((agent.Id, work.Doing, work.At)))
            {
                continue;
            }

            var others = _works.Count(w => w.Agent == agent && w.Work.Doing == Doing.Working && now - w.Work.At < Works.Longest);
            var text = agent.Name + work.Doing switch
            {
                Doing.Asking => " needs your answer",
                Doing.Failed => $" stopped with a problem, after {InFull(work.Took)}",
                _ => $" is done, after {InFull(work.Took)}",
            } + (others == 0 ? "" : $". It still works in {(others == 1 ? "1 other conversation" : $"{others} other conversations")}");
            app.Current?.Network.Print(app.Current, LineKind.Info, Levels.ClientCrap, text);
            app.Announcer.Hint(text);
        }
    }

    /// <summary>Whether a limit is that full for the first time since it started.</summary>
    internal static bool IsNews(Dictionary<(string Tool, string Limit), DateTimeOffset?> warned, string tool, Limit limit, int most)
    {
        var isKnown = warned.TryGetValue((tool, limit.Name), out var before);
        if (isKnown && ((before is null && limit.Percent < most) || limit.Resets - before > _sameReset))
        {
            // It started again.
            warned.Remove((tool, limit.Name));
            isKnown = false;
        }

        if (isKnown || limit.Percent >= most)
        {
            warned[(tool, limit.Name)] = limit.Resets ?? before;
        }

        return !isKnown && limit.Percent >= most;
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
                TokensOf(usage) > 0 ? $"{Write(TokensOf(usage))} tokens in {Words.Count(TodayOf(usage).Answers, "answer")} today" : "nothing today",
                now - usage.UsedAt < TimeSpan.FromMinutes(1) ? "used just now" : $"last used {Words.Of(now - usage.UsedAt)} ago",
            ];
            c.Show($"{agent.Name}: {string.Join(", ", parts.Where(p => p.Length > 0))}");
            if (agent is ClaudeCode && usage.Limits.Count == 0)
            {
                c.Show("Claude Code hasn't written down your limits lately. It does when you type /usage in its terminal version, or all the time through its status line, which the plugin's README explains");
            }
        }

        return Answer(c, _known.Count switch { 0 => "No AI app that this plugin knows was used in the last 7 days", 1 => "1 AI app listed", var count => $"{count} AI apps listed" }, _known.Count > 0);
    }

    // ---- Announcing it, where the user wants that.

    private static string NameOf(Conversation where) => $"{where.Network.Title}/{where.Name}";

    /// <summary>The same for the plugin itself, since two networks can have one name.</summary>
    private static string KeyOf(Conversation where) => $"{where.Network.Config.Id}/{where.Name}";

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
                    && (!_told.TryGetValue(KeyOf(c), out var before) || now - before >= every))] : [];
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
            if (_isOver)
            {
                return;
            }

            Warn(applecat.App);
            if (!isAnnouncedAnywhere || Due().Count == 0)
            {
                return;
            }

            foreach (var where in Due())
            {
                _told[KeyOf(where)] = applecat.App.Clock.GetUtcNow();
                _ = applecat.TellAsync(where, format());
            }
        }
        finally
        {
            _isWatching = false;
        }
    }
}
