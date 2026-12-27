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
/// Claude Code writes down how many tokens each answer took.
/// </summary>
internal sealed class ClaudeCode(string folder, ClaudeLimits limits) : IAgent
{
    private readonly NewLines _lines = new(Path.Combine(folder, "projects"));

    /// <summary>By answer: each is written several times while it comes, and again when a conversation is continued.</summary>
    private readonly Dictionary<string, (DateTimeOffset Time, long Tokens, long Repeated)> _answers = [];
    private DateTimeOffset _usedAt;
    private string _model = "";

    public string Id => "claude";

    public string Name => "Claude Code";

    public static ClaudeCode OfUser()
    {
        var home = Environment.GetEnvironmentVariable("USERPROFILE") ?? Environment.GetEnvironmentVariable("HOME") ?? "";
        var own = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } folder ? folder : null;
        return new(own ?? Path.Combine(home, ".claude"),
            new ClaudeLimits(Path.Combine(home, ".plain-usage.json"), Path.Combine(own ?? home, ".claude.json"), () => ClaudeCommand.Ask(home)));
    }

    public Usage? Read(DateTimeOffset now, bool mayAsk = false)
    {
        var today = Day.Start(now);
        foreach (var old in _answers.Where(a => a.Value.Time < today).Select(a => a.Key).ToList())
        {
            _answers.Remove(old);
        }

        _lines.Read(today, now - Day.Longest, (_, line) => See(line, today), static _ => { });
        return _usedAt < now - Day.Longest ? null
            : new Usage(Name, Words.Model(_model), _answers.Values.Sum(a => a.Tokens), _answers.Values.Sum(a => a.Repeated), limits.Read(now, _usedAt, mayAsk), _usedAt);
    }

    private void See(ReadOnlyMemory<byte> line, DateTimeOffset today)
    {
        // Most lines are something else, and long.
        if (line.Span.IndexOf("\"usage\""u8) < 0 || !Json.TryParse(line, out var document))
        {
            return;
        }

        using (document)
        {
            JsonElement? all = document.RootElement;
            var message = all.In("message");
            if (all.In("type").Text() != "assistant" || message.In("usage") is not { } usage || all.In("timestamp").Time() is not { } time)
            {
                return;
            }

            // What it says itself, such as that a limit is reached, is from no model.
            if (message.In("model").Text() is not { Length: > 0 } model || model[0] == '<')
            {
                return;
            }

            if (time >= _usedAt)
            {
                (_usedAt, _model) = (time, model);
            }

            if (time >= today && message.In("id").Text() is { Length: > 0 } id)
            {
                JsonElement? its = usage;
                var tokens = its.In("input_tokens").Number() + its.In("cache_creation_input_tokens").Number() + its.In("output_tokens").Number();
                if (!_answers.TryGetValue(id, out var known) || tokens >= known.Tokens)
                {
                    _answers[id] = (time, tokens, its.In("cache_read_input_tokens").Number());
                }
            }
        }
    }
}
