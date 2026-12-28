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
    private readonly NewLines _lines = new(Path.Combine(folder, "sessions"));
    private readonly Dictionary<string, Conversation> _conversations = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The answers of today, and the file each was found in first. A conversation that goes on from another has those of that one too.</summary>
    private readonly Dictionary<string, (string File, DateTimeOffset Time, string Model, string Thread, Count Count)> _answers = [];

    /// <summary>The conversations that Codex started by itself, by their ids. The copy of an answer has the id of the conversation that it was given in.</summary>
    private readonly HashSet<string> _helpers = [];

    /// <summary>What it did today besides, by its id: each tool that it used, and each search.</summary>
    private readonly Dictionary<string, (string File, bool IsSearch)> _done = [];

    /// <summary>Each time today that a conversation was made shorter. A copy of it has the same time.</summary>
    private readonly HashSet<DateTimeOffset> _shortened = [];

    /// <summary>A model can have a limit of its own, besides the one of the plan.</summary>
    private readonly Dictionary<string, (DateTimeOffset At, List<Limit> Limits, string Plan)> _limits = [];
    private DateTimeOffset _today;
    private DateTimeOffset _usedAt;
    private (DateTimeOffset At, string Model, string Effort, long Context, long Window) _last;
    private string _lastFile = "";
    private string _version = "";
    private DateTimeOffset _versionAt;

    /// <summary>What one file has.</summary>
    private sealed class Conversation
    {
        /// <summary>Codex starts some by itself, such as to look over what it is about to do.</summary>
        public bool? IsHelper { get; set; }

        public string Model { get; set; } = "";

        public string Effort { get; set; } = "";

        /// <summary>What it took up to the last answer.</summary>
        public Count? Total { get; set; }

        public string Id { get; set; } = "";

        /// <summary>What it took today, from its totals. Versions of Codex before the records have only these.</summary>
        public Count Counted { get; set; }

        public int CountedAnswers { get; set; }

        /// <summary>What the records of answers have that are in this file, also those copied from another. They also have what shortening the conversation took.</summary>
        public Count Recorded { get; set; }

        public int RecordedAnswers { get; set; }

        /// <summary>What the totals have and no record does.</summary>
        public Share Unrecorded => Counted - Recorded is var more && more.Tokens > 0
            ? new(new(Math.Max(0, more.Read), Math.Max(0, more.Written), Math.Max(0, more.Thinking), Math.Max(0, more.Repeated)), Math.Max(0, CountedAnswers - RecordedAnswers), null) : default;
    }

    public string Id => "codex";

    public string Name => "Codex";

    public string Program => "codex";

    public static Codex OfUser() => new(Environment.GetEnvironmentVariable("CODEX_HOME") is { Length: > 0 } own ? own
        : Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE") ?? Environment.GetEnvironmentVariable("HOME") ?? "", ".codex"));

    public Usage? Read(DateTimeOffset now)
    {
        if (Day.Start(now) is var today && today != _today)
        {
            _today = today;
            _answers.Clear();
            _done.Clear();
            _shortened.Clear();
            foreach (var one in _conversations.Values)
            {
                (one.Counted, one.CountedAnswers, one.Recorded, one.RecordedAnswers) = (default, 0, default, 0);
            }
        }

        _lines.Read(today, now - Day.Longest, See, Forget, () => _last.At > DateTimeOffset.MinValue);
        if (_usedAt < now - Day.Longest)
        {
            return null;
        }

        var all = _conversations.Values;

        // The limit of a single model isn't the one of the plan.
        var known = _limits.GetValueOrDefault("codex");
        var isKnown = known.Limits is not null && known.At >= _usedAt - _old;
        Share Of(bool isHelper) => all.Where(c => (c.IsHelper == true) == isHelper).Select(c => c.Unrecorded)
            .Concat(_answers.Values.Where(a => _helpers.Contains(a.Thread) == isHelper).Select(a => new Share(a.Count, 1, null))).Aggregate(default(Share), (sum, one) => sum + one);
        var chats = _answers.Values.Select(a => a.Thread).Where(t => !_helpers.Contains(t))
            .Concat(all.Where(c => c.IsHelper != true && c.Unrecorded.Answers > 0).Select(c => c.Id)).ToList();
        return new Usage(Name, _last.Model, Of(isHelper: false), Of(isHelper: true), isKnown ? known.Limits!.FindAll(l => l.Resets > now) : [], _usedAt)
        {
            Effort = _last.Effort,
            Plan = isKnown ? known.Plan : "",
            Context = _last.Context,
            Window = _last.Window,
            Conversations = chats.Distinct().Count(),
            Conversation = _conversations.TryGetValue(_lastFile, out var last) ? _answers.Values.Where(a => a.Thread == last.Id).Aggregate(last.Unrecorded.Count, (sum, a) => sum + a.Count) : default,
            Models = [.. _answers.Values.Where(a => a.Model.Length > 0).GroupBy(a => a.Model).OrderByDescending(g => g.Count()).Select(g => g.Key)],
            Worked = Words.Worked(_answers.Values.Select(a => a.Time)),
            Tools = _done.Values.Count(d => !d.IsSearch),
            Searches = _done.Values.Count(d => d.IsSearch),
            Shortened = _shortened.Count,
            Version = _version,
        };
    }

    private void Forget(string file)
    {
        _conversations.Remove(file);
        foreach (var answer in _answers.Where(a => a.Value.File.Equals(file, StringComparison.OrdinalIgnoreCase)).Select(a => a.Key).ToList())
        {
            _answers.Remove(answer);
        }

        foreach (var one in _done.Where(d => d.Value.File.Equals(file, StringComparison.OrdinalIgnoreCase)).Select(d => d.Key).ToList())
        {
            _done.Remove(one);
        }
    }

    private void See(string file, ReadOnlyMemory<byte> line)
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
                _conversations[file] = conversation = new Conversation { Id = file };
            }

            var time = all.In("timestamp").Time();
            switch (all.In("type").Text())
            {
                case "session_meta":
                    // One that goes on from another has the beginning of that one after its own.
                    if (conversation.IsHelper is null)
                    {
                        conversation.IsHelper = its.In("source").In("subagent") is not null;
                        conversation.Id = its.In("id").Text() is { Length: > 0 } own ? own : file;
                        if (conversation.IsHelper == true)
                        {
                            _helpers.Add(conversation.Id);
                        }
                    }

                    _version = its.In("cli_version").Text() is { Length: > 0 } version && time >= _versionAt ? version : _version;
                    _versionAt = time > _versionAt ? time.Value : _versionAt;
                    break;
                case "turn_context":
                    (conversation.Model, conversation.Effort) = (its.In("model").Text(), its.In("effort").Text());
                    break;
                case "token_usage_record" when time is { } at && its.In("response_id").Text() is { Length: > 0 } id:
                    if (at >= _today)
                    {
                        var count = Of(its.In("usage"));
                        conversation.Recorded += count;
                        conversation.RecordedAnswers++;
                        _answers.TryAdd(id, (file, at, its.In("model").Text(), its.In("thread_id").Text() is { Length: > 0 } thread ? thread : conversation.Id, count));
                    }

                    break;
                case "event_msg" when its.In("type").Text() == "token_count" && time is { } at:
                    See(file, conversation, its, at);
                    break;
                case "response_item" when time >= _today && its.In("type").Text() is ("function_call" or "custom_tool_call" or "local_shell_call" or "web_search_call") and var kind:
                    if ((its.In("call_id").Text() is { Length: > 0 } call ? call : its.In("id").Text()) is { Length: > 0 } one)
                    {
                        _done.TryAdd(one, (file, kind == "web_search_call"));
                    }

                    break;
                case "compacted" when time >= _today:
                    _shortened.Add(time.Value);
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

    private void See(string file, Conversation conversation, JsonElement? its, DateTimeOffset time)
    {
        // It can come with new limits only, and with the same totals again.
        var info = its.In("info");
        var isNew = false;
        if (info.In("total_token_usage") is { } all)
        {
            var total = Of(all);

            // A conversation that goes on from another starts with what that took.
            var more = conversation.Total is { } before && total.Tokens >= before.Tokens && total.Repeated >= before.Repeated ? total - before : Of(info.In("last_token_usage"));
            isNew = conversation.Total is null || more.Tokens + more.Repeated > 0;
            conversation.Total = total;
            if (time >= _today && more.Tokens + more.Repeated > 0)
            {
                conversation.Counted += more;
                conversation.CountedAnswers++;
            }
        }

        _usedAt = isNew && time > _usedAt ? time : _usedAt;
        if (isNew && conversation.IsHelper != true && time >= _last.At)
        {
            _last = (time, conversation.Model, conversation.Effort, info.In("last_token_usage").In("total_tokens").Number(), info.In("model_context_window").Number());
            _lastFile = file;
        }

        var limits = its.In("rate_limits");
        var name = limits.In("limit_id").Text() is { Length: > 0 } id ? id : "codex";
        List<Limit> found = [.. new[] { limits.In("primary"), limits.In("secondary") }
            .Where(l => l.In("used_percent").Fraction() is not null && l.In("window_minutes").Number() > 0 && l.In("resets_at").Number() is > 0 and < uint.MaxValue)
            .Select(l => new Limit(NameOf(l.In("window_minutes").Number()), l.In("used_percent").Fraction()!.Value, DateTimeOffset.FromUnixTimeSeconds(l.In("resets_at").Number())))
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
