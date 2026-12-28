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
    private readonly Dictionary<string, string> _answers = [];

    /// <summary>A model can have a limit of its own, besides the one of the plan.</summary>
    private readonly Dictionary<string, (DateTimeOffset At, List<Limit> Limits, string Plan)> _limits = [];
    private DateTimeOffset _today;
    private DateTimeOffset _usedAt;
    private (DateTimeOffset At, string Model, string Effort, long Context, long Window) _last;

    /// <summary>What one file has.</summary>
    private sealed class Conversation
    {
        /// <summary>Codex starts some by itself, such as to look over what it is about to do.</summary>
        public bool? IsHelper { get; set; }

        public string Model { get; set; } = "";

        public string Effort { get; set; } = "";

        /// <summary>What it took up to the last answer.</summary>
        public Count? Total { get; set; }

        /// <summary>What it took today, from its totals. Versions of Codex before the records have only these.</summary>
        public Count Counted { get; set; }

        public int CountedAnswers { get; set; }

        public bool HasRecords { get; set; }

        /// <summary>What it took today, from the record of each answer. They also have what shortening the conversation took.</summary>
        public Count Recorded { get; set; }

        public int RecordedAnswers { get; set; }

        public Count Today => HasRecords ? Recorded : Counted;

        public int Answers => HasRecords ? RecordedAnswers : CountedAnswers;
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
        var known = _limits.TryGetValue("codex", out var plan) ? plan : _limits.Values.OrderByDescending(l => l.At).FirstOrDefault();
        var isKnown = known.Limits is not null && known.At >= _usedAt - _old;
        return new Usage(Name, _last.Model, all.Aggregate(default(Count), (sum, c) => sum + c.Today), isKnown ? known.Limits!.FindAll(l => l.Resets > now) : [], _usedAt)
        {
            Effort = _last.Effort,
            Plan = isKnown ? known.Plan : "",
            Context = _last.Context,
            Window = _last.Window,
            Answers = all.Sum(c => c.Answers),
            Conversations = all.Count(c => c.IsHelper != true && c.Answers > 0),
        };
    }

    private void Forget(string file)
    {
        _conversations.Remove(file);
        foreach (var answer in _answers.Where(a => a.Value.Equals(file, StringComparison.OrdinalIgnoreCase)).Select(a => a.Key).ToList())
        {
            _answers.Remove(answer);
        }
    }

    private void See(string file, ReadOnlyMemory<byte> line)
    {
        // Most lines are something else, and long.
        var span = line.Span;
        if ((span.IndexOf("\"token_count\""u8) < 0 && span.IndexOf("\"token_usage_record\""u8) < 0 && span.IndexOf("\"turn_context\""u8) < 0 && span.IndexOf("\"session_meta\""u8) < 0)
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
                _conversations[file] = conversation = new Conversation();
            }

            var time = all.In("timestamp").Time();
            switch (all.In("type").Text())
            {
                case "session_meta":
                    // One that goes on from another has the beginning of that one after its own.
                    conversation.IsHelper ??= its.In("source").In("subagent") is not null;
                    break;
                case "turn_context":
                    (conversation.Model, conversation.Effort) = (its.In("model").Text(), its.In("effort").Text());
                    break;
                case "token_usage_record" when time is { } at && its.In("response_id").Text() is { Length: > 0 } id:
                    conversation.HasRecords = true;
                    if (at >= _today && _answers.TryAdd(id, file))
                    {
                        conversation.Recorded += Of(its.In("usage"));
                        conversation.RecordedAnswers++;
                    }

                    break;
                case "event_msg" when its.In("type").Text() == "token_count" && time is { } at:
                    See(conversation, its, at);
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

    private void See(Conversation conversation, JsonElement? its, DateTimeOffset time)
    {
        var info = its.In("info");
        if (info.In("total_token_usage") is { } all)
        {
            var total = Of(all);

            // A conversation that goes on from another starts with what that took.
            var more = conversation.Total is { } before && total.Tokens >= before.Tokens && total.Repeated >= before.Repeated ? total - before : Of(info.In("last_token_usage"));
            conversation.Total = total;
            if (time >= _today && more.Tokens + more.Repeated > 0)
            {
                conversation.Counted += more;
                conversation.CountedAnswers++;
            }
        }

        _usedAt = time > _usedAt ? time : _usedAt;
        if (conversation.IsHelper != true && time >= _last.At)
        {
            _last = (time, conversation.Model, conversation.Effort, info.In("last_token_usage").In("total_tokens").Number(), info.In("model_context_window").Number());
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
