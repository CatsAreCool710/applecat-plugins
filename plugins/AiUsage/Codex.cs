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

using System.Text.Json;

namespace AiUsage;

/// <summary>
/// Codex writes down after each answer how much it took, how full the conversation is, and how much
/// of the plan is used.
/// </summary>
internal sealed class Codex(string folder) : IAgent
{
    /// <summary>What was known this long before the last answer may be of another plan.</summary>
    private static readonly TimeSpan _old = TimeSpan.FromHours(1);
    private readonly NewLines _lines = new(Path.Combine(folder, "sessions"), Path.Combine(folder, "archived_sessions"));

    /// <summary>What each file has. One that goes on from another begins with a copy of that one, so what is there twice is sorted out once all are read.</summary>
    private readonly Dictionary<string, Conversation> _conversations = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A model can have a limit of its own, besides the one of the plan.</summary>
    private readonly Dictionary<string, (DateTimeOffset At, List<Limit> Limits, string Plan)> _limits = [];
    private string _version = "";
    private DateTimeOffset _versionAt;

    /// <summary>An answer that Codex recorded by itself, with its id. The copy of one has the id of the conversation that it was given in, or none.</summary>
    private sealed record Answer(string Id, DateTimeOffset At, string Model, string Thread, Count Count);

    /// <summary>What a conversation took in all up to a time, and what was new then.</summary>
    private sealed record Counter(DateTimeOffset At, string Model, Count Total, Count Last, Count More);

    /// <summary>What one file has, of today and later.</summary>
    private sealed class Conversation(string file)
    {
        public string File { get; } = file;

        /// <summary>Codex starts some by itself, such as to look over what it is about to do.</summary>
        public bool? IsHelper { get; set; }

        public string Id { get; set; } = file;

        public DateTimeOffset? Began { get; set; }

        /// <summary>The conversations that this one goes on from.</summary>
        public HashSet<string> Before { get; } = [];

        public string Model { get; set; } = "";

        public string Effort { get; set; } = "";

        /// <summary>What it took up to the last answer.</summary>
        public Count? Total { get; set; }

        /// <summary>Every total that it had, to know a copy by.</summary>
        public Dictionary<(Count Total, Count Last), DateTimeOffset> Totals { get; } = [];

        public List<Answer> Answers { get; } = [];

        /// <summary>Versions of Codex before the records have only these.</summary>
        public List<Counter> Counters { get; } = [];

        /// <summary>What it did besides, by its id: each tool that it used, and each search.</summary>
        public List<(string Id, DateTimeOffset At, bool IsSearch)> Done { get; } = [];

        public long Calls { get; set; }

        /// <summary>Each time that it was made shorter. A copy of it has the same time.</summary>
        public List<DateTimeOffset> Shortened { get; } = [];

        /// <summary>The last answer that the totals or a record tell of.</summary>
        public (DateTimeOffset At, string Model, string Effort)? Counted { get; set; }

        public (Answer Answer, string Model, string Effort)? Recorded { get; set; }

        public long Context { get; set; }

        public long Window { get; set; }

        /// <summary>One goes on from the other, both go on from the same one, or they have an answer in common. Only then can what is in both be a copy.</summary>
        public bool IsKinOf(Conversation other) => this == other || Id == other.Id || Before.Contains(other.Id) || other.Before.Contains(Id) || Before.Overlaps(other.Before)
            || Answers.Exists(a => other.Answers.Exists(b => b.Id == a.Id));

        /// <summary>It isn't from a conversation that this one goes on from.</summary>
        public bool IsOwn(Answer answer) => answer.Thread.Length == 0 || answer.Thread == Id;

        public void Drop(DateTimeOffset before)
        {
            Answers.RemoveAll(a => a.At < before);
            Counters.RemoveAll(c => c.At < before);
            Done.RemoveAll(d => d.At < before);
            Shortened.RemoveAll(s => s < before);
        }
    }

    public string Id => "codex";

    public string Name => "Codex";

    public string Program => "codex";

    public static Codex OfUser() => new(Environment.GetEnvironmentVariable("CODEX_HOME") is { Length: > 0 } own ? own
        : Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE") ?? Environment.GetEnvironmentVariable("HOME") ?? "", ".codex"));

    public Usage? Read(DateTimeOffset now)
    {
        var today = Day.Start(now);
        foreach (var one in _conversations.Values)
        {
            one.Drop(today);
        }

        _lines.Read(today, now - Day.Longest, (file, line) => See(file, line, today), file => _conversations.Remove(file),
            () => _conversations.Values.Any(c => c.IsHelper != true && (c.Counted ?? (object?)c.Recorded) is not null),
            file => _conversations.TryGetValue(file, out var old) ? _conversations.Values.Any(c => c != old && c.Before.Contains(old.Id))
                : _conversations.Values.Any(c => c.Before.Any(id => Path.GetFileNameWithoutExtension(file).EndsWith("-" + id, StringComparison.OrdinalIgnoreCase)
                    || Path.GetFileNameWithoutExtension(file).Equals(id, StringComparison.OrdinalIgnoreCase))));

        // The first of them that has something is where it was, and the others have copies. So one that others go on from
        // comes before them, whatever their times and names say, and nothing depends on which file was read first.
        List<Conversation> known = [.. _conversations.Values.OrderBy(c => c.Began).ThenBy(c => c.File, StringComparer.Ordinal)];
        var byId = known.ToLookup(c => c.Id);
        List<Conversation> BeforeOf(Conversation one) => [.. one.Before.SelectMany(id => byId[id]).Where(c => c != one)];
        var all = new List<Conversation>();
        var placed = new HashSet<Conversation>();
        void Place(Conversation one)
        {
            if (placed.Add(one))
            {
                BeforeOf(one).ForEach(Place);
                all.Add(one);
            }
        }

        known.ForEach(Place);
        var parents = new Dictionary<Conversation, HashSet<Conversation>>();
        foreach (var one in all)
        {
            var earlier = parents[one] = [];
            foreach (var parent in BeforeOf(one))
            {
                earlier.Add(parent);
                if (parents.TryGetValue(parent, out var previous))
                {
                    earlier.UnionWith(previous);
                }
            }

            earlier.Remove(one);
        }

        var helpers = all.Where(c => c.IsHelper == true).Select(c => c.Id).ToHashSet();
        var answers = new Dictionary<string, (Conversation In, Answer Answer)>();
        foreach (var one in all)
        {
            foreach (var answer in one.Answers)
            {
                // Keep the copy only if the original file has lost its answers altogether.
                if (!one.IsOwn(answer) && !byId[answer.Thread].Any(c => c.Counted is null && c.Recorded is null))
                {
                    continue;
                }

                if (!answers.TryGetValue(answer.Id, out var first))
                {
                    answers[answer.Id] = (one, answer);
                }
                else if (first.Answer.Thread.Length == 0 && answer.Thread.Length > 0)
                {
                    answers[answer.Id] = (first.In, first.Answer with { Thread = answer.Thread });
                }
            }
        }

        // A read can end after midnight. What is of tomorrow waits for it.
        bool IsToday(DateTimeOffset time) => Day.Start(time) == today;
        var counted = new Dictionary<(DateTimeOffset At, Count Total), List<Conversation>>();
        var shares = new List<(string Thread, Share Share)>();
        var worked = answers.Values.Where(a => IsToday(a.Answer.At)).Select(a => (a.Answer.At, a.Answer.Model)).ToList();
        foreach (var one in all)
        {
            // Two that have nothing to do with each other can have the same total at the same time.
            bool IsCopy(Counter counter)
            {
                if (!counted.TryGetValue((counter.At, counter.Total), out var having))
                {
                    counted[(counter.At, counter.Total)] = having = [];
                }

                var isCopy = having.Exists(one.IsKinOf);
                having.Add(one);
                return isCopy;
            }

            var copied = one.Answers.Where(a => !one.IsOwn(a)).Select(a => a.Count).ToList();
            var own = one.Counters.Where(c =>
            {
                var fromRecord = copied.Remove(c.Last);
                return !IsCopy(c) && !fromRecord && IsToday(c.At)
                    && !parents[one].Any(b => b.Totals.TryGetValue((c.Total, c.Last), out var at) && at <= (one.Began ?? c.At));
            }).ToList();
            var recorded = one.Answers.Where(a => IsToday(a.At) && one.IsOwn(a) && answers[a.Id].In == one).ToList();
            var missing = Unrecorded(own, recorded);
            shares.Add((one.Id, new(missing.Aggregate(default(Count), (sum, c) => sum + c.More), missing.Count, null)));
            worked.AddRange(missing.Select(c => (c.At, c.Model)));
        }

        shares.AddRange(answers.Values.Where(a => IsToday(a.Answer.At)).Select(a => (a.Answer.Thread.Length > 0 ? a.Answer.Thread : a.In.Id, new Share(a.Answer.Count, 1, null))));
        shares.RemoveAll(s => s.Share == default);

        var uses = all.SelectMany(c => new[]
        {
            c.Counted is { } it ? (c.IsHelper, c, it.At, it.Model, it.Effort) : default,
            c.Recorded is { } at && (answers.TryGetValue(at.Answer.Id, out var where) ? where.In == c : c.IsOwn(at.Answer)) ? (c.IsHelper, c, at.Answer.At, at.Model, at.Effort) : default,
        }).Where(u => u.c is not null).OrderBy(u => u.At).ToList();
        if (uses.Count == 0 || uses[^1].At < now - Day.Longest)
        {
            return null;
        }

        var usedAt = uses[^1].At;
        var last = uses.LastOrDefault(u => u.IsHelper != true);
        var done = all.SelectMany(c => c.Done).Where(d => IsToday(d.At)).DistinctBy(d => d.Id).ToList();

        // The limit of a single model isn't the one of the plan.
        var plan = _limits.GetValueOrDefault("codex");
        var isKnown = plan.Limits is not null && plan.At >= usedAt - _old;
        var assisting = all.Where(c => c.IsHelper == true && last.c is not null && parents[c].Contains(last.c)).Select(c => c.Id).ToHashSet();
        Share Of(bool isHelper) => shares.Where(s => helpers.Contains(s.Thread) == isHelper).Aggregate(default(Share), (sum, s) => sum + s.Share);
        return new Usage(Name, last.Model ?? "", Of(isHelper: false), Of(isHelper: true), isKnown ? plan.Limits!.FindAll(l => l.Resets > now) : [], usedAt)
        {
            Effort = last.Effort ?? "",
            Plan = isKnown ? plan.Plan : "",
            Context = last.c?.Context ?? 0,
            Window = last.c?.Window ?? 0,
            Conversations = shares.Where(s => s.Share.Answers > 0 && !helpers.Contains(s.Thread)).Select(s => s.Thread).Distinct().Count(),
            Conversation = shares.Where(s => s.Thread == last.c?.Id).Aggregate(default(Count), (sum, s) => sum + s.Share.Count),
            ConversationHelpers = shares.Where(s => assisting.Contains(s.Thread)).Aggregate(default(Count), (sum, s) => sum + s.Share.Count),
            Models = [.. worked.Where(a => a.Model.Length > 0).GroupBy(a => a.Model).OrderByDescending(g => g.Count()).Select(g => g.Key)],
            Worked = Words.Worked(worked.Select(a => a.At)),
            Tools = done.Count(d => !d.IsSearch),
            Searches = done.Count(d => d.IsSearch),
            Shortened = all.SelectMany(c => c.Shortened).Where(IsToday).Distinct().Count(),
            Version = _version,
        };
    }

    /// <summary>What the totals of a conversation have and no record of it does. The records also have what shortening the conversation took, which no total has.</summary>
    private static List<Counter> Unrecorded(List<Counter> counters, List<Answer> recorded)
    {
        // Thinking is part of the output, and isn't given separately in every total.
        static Count Tokens(Count count) => count with { Thinking = 0 };
        var unmatched = new List<Answer>(recorded);
        var missing = new List<Counter>();
        var previous = DateTimeOffset.MinValue;
        foreach (var counter in counters)
        {
            var match = unmatched.FindIndex(a => Tokens(a.Count) == Tokens(counter.Last));
            if (match >= 0)
            {
                unmatched.RemoveAt(match);
            }

            // A jump can include earlier answers whose counters are missing.
            // Only unused records in this interval can explain the extra amount.
            var extra = counter.More - counter.Last;
            if (extra.Tokens + extra.Repeated > 0)
            {
                foreach (var answer in unmatched.FindAll(a => a.At >= previous && a.At <= counter.At))
                {
                    var left = extra - answer.Count;
                    if (left.Read >= 0 && left.Written >= 0 && left.Repeated >= 0)
                    {
                        extra = left with { Thinking = Math.Max(0, left.Thinking) };
                        unmatched.Remove(answer);
                    }
                }
            }

            var more = match < 0 ? counter.Last : default;
            if (extra.Tokens + extra.Repeated > 0)
            {
                more += extra;
            }

            if (more.Tokens + more.Repeated > 0)
            {
                missing.Add(counter with { More = more });
            }

            previous = counter.At;
        }

        return missing;
    }

    private void See(string file, ReadOnlyMemory<byte> line, DateTimeOffset today)
    {
        // Most lines are something else, and long.
        var span = line.Span;
        var isDone = span.IndexOf("_call\""u8) >= 0 && span.IndexOf("\"response_item\""u8) >= 0;
        var isShortened = span[..Math.Min(span.Length, 200)].IndexOf("\"compacted\""u8) >= 0;
        if ((!isDone && !isShortened && span.IndexOf("\"token_count\""u8) < 0 && span.IndexOf("\"token_usage_record\""u8) < 0 && span.IndexOf("\"turn_context\""u8) < 0 && span.IndexOf("\"session_meta\""u8) < 0)
            || !Json.TryParse(line, out var document))
        {
            return;
        }

        using (document)
        {
            JsonElement? all = document.RootElement;
            var its = all.In("payload");
            if (!_conversations.TryGetValue(file, out var conversation))
            {
                _conversations[file] = conversation = new Conversation(file);
            }

            var time = all.In("timestamp").Time();
            conversation.Began ??= time;
            switch (all.In("type").Text())
            {
                case "session_meta":
                    // One that goes on from another has the beginning of that one after its own.
                    var id = its.In("id").Text();
                    if (conversation.IsHelper is null)
                    {
                        conversation.IsHelper = its.In("source").In("subagent") is not null;
                        conversation.Id = id.Length > 0 ? id : file;
                        if (its.In("source").In("subagent").In("thread_spawn").In("parent_thread_id").Text() is { Length: > 0 } parent)
                        {
                            conversation.Before.Add(parent);
                        }

                        id = its.In("forked_from_id").Text();
                    }

                    if (id.Length > 0)
                    {
                        conversation.Before.Add(id);
                    }

                    _version = its.In("cli_version").Text() is { Length: > 0 } version && time >= _versionAt ? version : _version;
                    _versionAt = time > _versionAt ? time.Value : _versionAt;
                    break;
                case "turn_context":
                    (conversation.Model, conversation.Effort) = (its.In("model").Text(), its.In("effort").Text());
                    break;
                case "token_usage_record" when time is { } at && its.In("response_id").Text() is { Length: > 0 } response:
                    var answer = new Answer(response, at, its.In("model").Text(), its.In("thread_id").Text(), Of(its.In("usage")));
                    if (!conversation.IsOwn(answer))
                    {
                        conversation.Before.Add(answer.Thread);
                    }

                    if (at >= today)
                    {
                        conversation.Answers.Add(answer);
                    }

                    // The totals follow it, but can be late or missing.
                    if (!(at < conversation.Recorded?.Answer.At))
                    {
                        conversation.Recorded = (answer, conversation.Model.Length > 0 ? conversation.Model : answer.Model, conversation.Effort);
                    }

                    break;
                case "event_msg" when its.In("type").Text() == "token_count" && time is { } at:
                    See(conversation, its, at, today);
                    break;
                case "response_item" when time is { } at && at >= today && its.In("type").Text() is ("function_call" or "custom_tool_call" or "local_shell_call" or "web_search_call" or "tool_search_call" or "image_generation_call") and var kind:
                    var one = its.In("call_id").Text() is { Length: > 0 } call ? call : its.In("id").Text();
                    conversation.Calls++;
                    conversation.Done.Add((one.Length > 0 ? one : $"{file}:{at.UtcTicks}:{conversation.Calls}", at, kind == "web_search_call"));

                    break;
                case "compacted" when time is { } at && at >= today:
                    conversation.Shortened.Add(at);
                    break;
            }
        }
    }

    /// <summary>The input has what was read again in it.</summary>
    private static Count Of(JsonElement? use)
    {
        var repeated = use.In("cached_input_tokens").Number();
        return new(Math.Max(0, use.In("input_tokens").Number() - repeated), use.In("output_tokens").Number(), use.In("reasoning_output_tokens").Number(), repeated);
    }

    private void See(Conversation conversation, JsonElement? its, DateTimeOffset time, DateTimeOffset today)
    {
        // It can come with new limits only, and with the same totals again.
        var info = its.In("info");
        if (info.In("total_token_usage") is { } all)
        {
            var (total, last) = (Of(all), Of(info.In("last_token_usage")));

            // A conversation that goes on from another starts with what that took.
            var more = conversation.Total is { } before && total.Tokens >= before.Tokens && total.Repeated >= before.Repeated ? total - before : last;
            var isMore = more.Tokens + more.Repeated > 0;
            if ((conversation.Total is null || isMore) && !(time < conversation.Counted?.At))
            {
                (conversation.Context, conversation.Window) = (info.In("last_token_usage").In("total_tokens").Number(), info.In("model_context_window").Number());

                // The first one can come before any answer, and then nothing was used yet.
                conversation.Counted = isMore ? (time, conversation.Model, conversation.Effort) : conversation.Counted;
            }

            conversation.Total = total;
            if (isMore)
            {
                conversation.Totals.TryAdd((total, last), time);
                if (time >= today)
                {
                    conversation.Counters.Add(new(time, conversation.Model, total, last, more));
                }
            }
        }

        var limits = its.In("rate_limits");
        var name = limits.In("limit_id").Text() is { Length: > 0 } id ? id : "codex";
        List<Limit> found = [.. new[] { limits.In("primary"), limits.In("secondary") }
            .Where(l => l.In("used_percent").Fraction() is not null && l.In("window_minutes").Number() is > 0 and < int.MaxValue && l.In("resets_at").Number() is > 0 and < uint.MaxValue)
            .Select(l => (Limit: l, Minutes: l.In("window_minutes").Number()))
            .Select(l => new Limit(NameOf(l.Minutes), l.Limit.In("used_percent").Fraction()!.Value, DateTimeOffset.FromUnixTimeSeconds(l.Limit.In("resets_at").Number())) { Length = TimeSpan.FromMinutes(l.Minutes) })
            .OrderBy(l => l.Resets)];
        if (found.Count > 0 && (!_limits.TryGetValue(name, out var known) || time >= known.At))
        {
            _limits[name] = (time, found, Words.Plan(limits.In("plan_type").Text()));
        }
    }

    private static string NameOf(long minutes) => minutes switch
    {
        10080 => "this week's limit",
        >= 40320 and <= 44640 => "this month's limit",
        >= 1440 when minutes % 1440 == 0 => $"the {minutes / 1440}-day limit",
        >= 60 when minutes % 60 == 0 => $"the {minutes / 60}-hour limit",
        _ => "the limit",
    };
}
