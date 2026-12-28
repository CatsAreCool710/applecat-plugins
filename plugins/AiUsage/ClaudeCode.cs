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

/// <summary>Claude Code writes down how many tokens each answer took.</summary>
internal sealed class ClaudeCode(string folder, ClaudeLimits limits) : IAgent
{
    private readonly NewLines _lines = new(Path.Combine(folder, "projects"));

    /// <summary>By answer: each is written several times while it comes, and again when a conversation is continued.</summary>
    private readonly Dictionary<string, Answer> _answers = [];

    /// <summary>What it did today besides, by its id: each tool that it used, and each time that a conversation was made shorter.</summary>
    private readonly Dictionary<string, (DateTimeOffset Time, bool IsTool)> _done = [];
    private IReadOnlyDictionary<string, ClaudePrice> _prices = new Dictionary<string, ClaudePrice>();
    private readonly Works _works = new();
    private DateTimeOffset _usedAt;
    private string _version = "";

    private sealed record Answer(DateTimeOffset Time, Count Count, double? Cost, string Conversation, string Model, int Searches, bool IsHelper);

    /// <summary>The last answer to the user. Claude Code starts helpers too, which can be of another model.</summary>
    private (DateTimeOffset At, string Model, string Effort, long Context, string Conversation) _last = (default, "", "", 0, "");

    public string Id => "claude";

    public string Name => "Claude Code";

    public string Program => "claude";

    public IReadOnlyList<Work> Works => _works.All;

    public static ClaudeCode OfUser()
    {
        var home = Environment.GetEnvironmentVariable("AIUSAGE_HOME") ?? Environment.GetEnvironmentVariable("USERPROFILE") ?? Environment.GetEnvironmentVariable("HOME") ?? "";
        var own = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } folder ? folder : null;
        var its = own ?? Path.Combine(home, ".claude");
        return new(its, new ClaudeLimits(Path.Combine(home, ".plain-usage.json"), Path.Combine(own ?? home, ".claude.json"), Path.Combine(its, "applecat-status.json")));
    }

    public Usage? Read(DateTimeOffset now)
    {
        var today = Day.Start(now);
        foreach (var old in _answers.Where(a => a.Value.Time < today).Select(a => a.Key).ToList())
        {
            _answers.Remove(old);
        }

        foreach (var old in _done.Where(d => d.Value.Time < today).Select(d => d.Key).ToList())
        {
            _done.Remove(old);
        }

        (var plan, _prices) = limits.Account();
        _lines.Read(today, now - Day.Longest, (file, line) => See(file, line, today), _works.Forget, () => _last.At > DateTimeOffset.MinValue);
        if (_usedAt < now - Day.Longest)
        {
            return null;
        }

        // A read can end after midnight. What is of tomorrow waits for it.
        var all = _answers.Values.Where(a => Day.Start(a.Time) == today).ToList();
        var done = _done.Values.Where(d => Day.Start(d.Time) == today).ToList();
        Share Of(bool isHelper) => all.Where(a => a.IsHelper == isHelper).Aggregate(default(Share), (sum, a) => sum + new Share(a.Count, 1, a.Cost));
        return new Usage(Name, Words.Model(_last.Model), Of(isHelper: false), Of(isHelper: true), limits.Read(now, _usedAt), _usedAt)
        {
            Effort = _last.Effort,
            Plan = plan,
            Context = _last.Context,
            Window = limits.WindowOf(_last.Conversation) is > 0 and var window ? window : WindowOf(_last.Model),
            Conversations = all.Select(a => a.Conversation).Distinct().Count(),
            Conversation = all.Where(a => a.Conversation == _last.Conversation).Aggregate(default(Count), (sum, a) => sum + a.Count),
            Models = [.. all.GroupBy(a => Words.Model(a.Model)).OrderByDescending(g => g.Count()).Select(g => g.Key)],
            Worked = Words.Worked(all.Select(a => a.Time)),
            Tools = done.Count(d => d.IsTool),
            Searches = all.Sum(a => a.Searches),
            Shortened = done.Count(d => !d.IsTool),
            Version = _version,
        };
    }

    /// <summary>How much a conversation can hold: 1 million tokens from version 4.6 on, and 200,000 before. 0 when the name says nothing of it.</summary>
    internal static long WindowOf(string model)
    {
        var parts = model.Split('-');
        return parts is not ["claude", _, var major, ..] || !int.TryParse(major, out var first) || major.Length > 2 ? 0
            : first > 4 || (first == 4 && parts.Length > 3 && parts[3].Length < 3 && int.TryParse(parts[3], out var second) && second >= 6) ? 1_000_000 : 200_000;
    }

    /// <summary>Follows what it does. Of what the user wrote, only what Claude Code itself puts at its beginning matters.</summary>
    private void Follow(string file, JsonElement? all, DateTimeOffset at)
    {
        // Other programs start it too, and get their answers themselves.
        if (all.In("isSidechain") is { ValueKind: JsonValueKind.True } || all.In("entrypoint").Text().StartsWith("sdk", StringComparison.Ordinal))
        {
            return;
        }

        var message = all.In("message");
        var content = message.In("content");
        List<JsonElement?> parts = content is { ValueKind: JsonValueKind.Array } array ? [.. array.EnumerateArray()] : [];
        switch (all.In("type").Text())
        {
            case "user" when parts.Exists(p => p.In("type").Text() == "tool_result"):
                parts.ForEach(p => _works.Answer(file, at, p.In("tool_use_id").Text()));
                break;
            case "user" when all.In("isMeta") is not { ValueKind: JsonValueKind.True } && all.In("isCompactSummary") is not { ValueKind: JsonValueKind.True }:
                var text = content.Text() is { Length: > 0 } whole ? whole : parts.Select(p => p.In("text").Text()).FirstOrDefault(t => t.Length > 0) ?? "";
                if (text.StartsWith("[Request interrupted", StringComparison.Ordinal))
                {
                    _works.End(file, at, Doing.Nothing);
                }
                else if (!text.StartsWith("<local-command", StringComparison.Ordinal) && !text.StartsWith("<bash-", StringComparison.Ordinal))
                {
                    _works.Ask(file, at, isSure: !text.StartsWith("<command-", StringComparison.Ordinal));
                }

                break;
            case "assistant" when all.In("isApiErrorMessage") is { ValueKind: JsonValueKind.True }:
                _works.End(file, at, Doing.Failed);
                break;
            case "assistant" when message.In("model").Text() is { Length: > 0 } model && model[0] != '<':
                if (parts.Find(p => p.In("name").Text() is "AskUserQuestion" or "ExitPlanMode") is { } question)
                {
                    _works.Question(file, at, ((JsonElement?)question).In("id").Text());
                }
                else if (message.In("stop_reason").Text() is "" or "tool_use" or "pause_turn")
                {
                    _works.GoOn(file, at);
                }
                else
                {
                    _works.End(file, at, Doing.Done);
                }

                break;
        }
    }

    private void See(string file, ReadOnlyMemory<byte> line, DateTimeOffset today)
    {
        // Most lines are something else, and long.
        var isShortened = line.Span.IndexOf("\"compact_boundary\""u8) >= 0;
        if ((!isShortened && line.Span.IndexOf("\"usage\""u8) < 0 && line.Span.IndexOf("\"type\":\"user\""u8) < 0 && line.Span.IndexOf("\"isApiErrorMessage\""u8) < 0) || !Json.TryParse(line, out var document))
        {
            return;
        }

        using (document)
        {
            JsonElement? all = document.RootElement;
            if (all.In("timestamp").Time() is not { } time)
            {
                return;
            }

            Follow(file, all, time);
            var isHelper = all.In("isSidechain") is { ValueKind: JsonValueKind.True };
            if (isShortened && all.In("type").Text() == "system" && all.In("subtype").Text() == "compact_boundary")
            {
                if (!isHelper && time >= _last.At && all.In("sessionId").Text() == _last.Conversation && all.In("compactMetadata").In("postTokens").Number() is > 0 and var left)
                {
                    _last.Context = left;
                }

                if (time >= today && all.In("uuid").Text() is { Length: > 0 } own)
                {
                    _done[own] = (time, false);
                }

                return;
            }

            // What it says itself, such as that a limit is reached, is from no model.
            var message = all.In("message");
            if (all.In("type").Text() != "assistant" || message.In("usage") is not { } usage || message.In("model").Text() is not { Length: > 0 } model || model[0] == '<')
            {
                return;
            }

            JsonElement? its = usage;
            var written = its.In("cache_creation_input_tokens").Number();
            var count = new Count(its.In("input_tokens").Number() + written, its.In("output_tokens").Number(), its.In("output_tokens_details").In("thinking_tokens").Number(), its.In("cache_read_input_tokens").Number());
            _usedAt = time > _usedAt ? time : _usedAt;
            if (!isHelper && time >= _last.At)
            {
                _last = (time, model, all.In("effort").Text(), count.Read + count.Repeated, all.In("sessionId").Text());
            }

            _version = all.In("version").Text() is { Length: > 0 } version ? version : _version;
            if (time >= today && message.In("content") is { ValueKind: JsonValueKind.Array } parts)
            {
                // Only which kind each part is.
                foreach (var part in parts.EnumerateArray().Select(p => (JsonElement?)p).Where(p => p.In("type").Text() == "tool_use" && p.In("id").Text().Length > 0))
                {
                    _done[part.In("id").Text()] = (time, true);
                }
            }

            if (time >= today && message.In("id").Text() is { Length: > 0 } id && (!_answers.TryGetValue(id, out var known) || count.Tokens >= known.Count.Tokens))
            {
                _answers[id] = new(time, count, _prices.TryGetValue(model, out var price) ? price.Of(its) : null, all.In("sessionId").Text(), model,
                    (int)its.In("server_tool_use").In("web_search_requests").Number(), isHelper);
            }
        }
    }
}
