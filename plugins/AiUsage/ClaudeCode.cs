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
    private readonly Dictionary<string, (DateTimeOffset Time, Count Count, double? Cost, string Conversation)> _answers = [];
    private IReadOnlyDictionary<string, ClaudePrice> _prices = new Dictionary<string, ClaudePrice>();
    private DateTimeOffset _usedAt;

    /// <summary>The last answer to the user. Claude Code starts helpers too, which can be of another model.</summary>
    private (DateTimeOffset At, string Model, string Effort, long Context, string Conversation) _last = (default, "", "", 0, "");

    public string Id => "claude";

    public string Name => "Claude Code";

    public string Program => "claude";

    public static ClaudeCode OfUser()
    {
        var home = Environment.GetEnvironmentVariable("USERPROFILE") ?? Environment.GetEnvironmentVariable("HOME") ?? "";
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

        (var plan, _prices) = limits.Account();
        _lines.Read(today, now - Day.Longest, (_, line) => See(line, today), static _ => { }, () => _last.At > DateTimeOffset.MinValue);
        if (_usedAt < now - Day.Longest)
        {
            return null;
        }

        var all = _answers.Values;
        return new Usage(Name, Words.Model(_last.Model), all.Aggregate(default(Count), (sum, a) => sum + a.Count), limits.Read(now, _usedAt), _usedAt)
        {
            Effort = _last.Effort,
            Plan = plan,
            Context = _last.Context,
            Window = limits.WindowOf(_last.Conversation) is > 0 and var window ? window : WindowOf(_last.Model),
            Answers = all.Count,
            Conversations = all.Select(a => a.Conversation).Distinct().Count(),

            // Without the price of one of them it would be too little.
            Cost = all.Count > 0 && all.All(a => a.Cost is not null) ? all.Sum(a => a.Cost) : null,
        };
    }

    /// <summary>How much a conversation can hold: 1 million tokens from version 4.6 on, and 200,000 before. 0 when the name says nothing of it.</summary>
    internal static long WindowOf(string model)
    {
        var parts = model.Split('-');
        return parts is not ["claude", _, var major, ..] || !int.TryParse(major, out var first) || major.Length > 2 ? 0
            : first > 4 || (first == 4 && parts.Length > 3 && parts[3].Length < 3 && int.TryParse(parts[3], out var second) && second >= 6) ? 1_000_000 : 200_000;
    }

    private void See(ReadOnlyMemory<byte> line, DateTimeOffset today)
    {
        // Most lines are something else, and long.
        var isShortened = line.Span.IndexOf("\"compact_boundary\""u8) >= 0;
        if ((!isShortened && line.Span.IndexOf("\"usage\""u8) < 0) || !Json.TryParse(line, out var document))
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

            var isHelper = all.In("isSidechain") is { ValueKind: JsonValueKind.True };
            if (isShortened && all.In("type").Text() == "system" && all.In("subtype").Text() == "compact_boundary")
            {
                if (!isHelper && time >= _last.At && all.In("sessionId").Text() == _last.Conversation && all.In("compactMetadata").In("postTokens").Number() is > 0 and var left)
                {
                    _last.Context = left;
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

            if (time >= today && message.In("id").Text() is { Length: > 0 } id && (!_answers.TryGetValue(id, out var known) || count.Tokens >= known.Count.Tokens))
            {
                _answers[id] = (time, count, _prices.TryGetValue(model, out var price) ? price.Of(its) : null, all.In("sessionId").Text());
            }
        }
    }
}
