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

/// <summary>Codex writes down after each answer how much its conversation took so far, and how much of the plan is used.</summary>
internal sealed class Codex(string folder) : IAgent
{
    private readonly NewLines _lines = new(Path.Combine(folder, "sessions"));

    /// <summary>For each conversation, what it took up to the last answer.</summary>
    private readonly Dictionary<string, (long Tokens, long Repeated)> _totals = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _models = new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset _today;
    private long _tokens;
    private long _repeated;
    private DateTimeOffset _usedAt;
    private string _model = "";
    private List<Limit> _limits = [];

    public string Id => "codex";

    public string Name => "Codex";

    public string Program => "codex";

    public static Codex OfUser() => new(Environment.GetEnvironmentVariable("CODEX_HOME") is { Length: > 0 } own ? own
        : Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE") ?? Environment.GetEnvironmentVariable("HOME") ?? "", ".codex"));

    public Usage? Read(DateTimeOffset now)
    {
        if (Day.Start(now) is var today && today != _today)
        {
            (_today, _tokens, _repeated) = (today, 0, 0);
        }

        _lines.Read(today, now - Day.Longest, See, file => _totals.Remove(file));
        return _usedAt < now - Day.Longest ? null : new Usage(Name, _model, _tokens, _repeated, _limits.FindAll(l => l.Resets > now), _usedAt);
    }

    private void See(string file, ReadOnlyMemory<byte> line)
    {
        var isCount = line.Span.IndexOf("\"token_count\""u8) >= 0;
        if ((!isCount && line.Span.IndexOf("\"turn_context\""u8) < 0) || !Json.TryParse(line, out var document))
        {
            return;
        }

        using (document)
        {
            JsonElement? all = document.RootElement;
            var its = all.In("payload");
            if (all.In("type").Text() == "turn_context")
            {
                _models[file] = its.In("model").Text();
            }
            else if (its.In("type").Text() == "token_count" && all.In("timestamp").Time() is { } time)
            {
                Count(file, its, time);
            }
        }
    }

    private void Count(string file, JsonElement? its, DateTimeOffset time)
    {
        // The input has what was read again in it.
        static (long Tokens, long Repeated) Of(JsonElement? use)
        {
            var repeated = use.In("cached_input_tokens").Number();
            return (use.In("input_tokens").Number() - repeated + use.In("output_tokens").Number(), repeated);
        }

        if (its.In("info").In("total_token_usage") is { } all)
        {
            var total = Of(all);

            // A conversation that goes on from another starts with what that took.
            var (tokens, repeated) = _totals.TryGetValue(file, out var before) && total.Tokens >= before.Tokens && total.Repeated >= before.Repeated
                ? (total.Tokens - before.Tokens, total.Repeated - before.Repeated) : Of(its.In("info").In("last_token_usage"));
            _totals[file] = total;
            if (time >= _today)
            {
                _tokens += tokens;
                _repeated += repeated;
            }
        }

        if (time < _usedAt)
        {
            return;
        }

        // Without limits now, those from before may be of another plan.
        (_usedAt, _model) = (time, _models.GetValueOrDefault(file, ""));
        var limits = its.In("rate_limits");
        _limits = [.. new[] { limits.In("primary"), limits.In("secondary") }.Where(l => l.In("used_percent").Fraction() is not null && l.In("resets_at").Number() is > 0 and < uint.MaxValue)
            .Select(l => new Limit(NameOf(l.In("window_minutes").Number()), l.In("used_percent").Fraction()!.Value, DateTimeOffset.FromUnixTimeSeconds(l.In("resets_at").Number())))
            .OrderBy(l => l.Resets)];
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
