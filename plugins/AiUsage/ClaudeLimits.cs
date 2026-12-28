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
/// How much of a Claude plan is used. Claude Code keeps what it knew last in its settings when the
/// user looks. It also gives it to the status line, which the user can have written to a file, and its
/// extension plain-usage keeps it in one too. None of them is ever started or asked from here.
/// </summary>
/// <param name="shared">The file of plain-usage.</param>
/// <param name="settings">The settings of Claude Code. Besides the limits, the kind of plan, the prices, and the number of the account are looked at, to know whether they are of the same one.</param>
/// <param name="status">What Claude Code gave the status line last.</param>
internal sealed class ClaudeLimits(string shared, string settings, string status)
{
    /// <summary>What was known this long before the last answer is too old to tell.</summary>
    private static readonly TimeSpan _old = TimeSpan.FromHours(1);
    private static readonly string[] _kinds = ["five_hour", "seven_day"];

    public List<Limit> Read(DateTimeOffset now, DateTimeOffset usedAt)
    {
        var known = Known();
        return known.At < usedAt - _old ? [] : [.. known.Limits.Where(l => l.Resets > now).OrderBy(l => l.Resets)];
    }

    /// <summary>How much a conversation can hold, when the status line was told of it.</summary>
    public long WindowOf(string conversation) => Read(status, all => conversation.Length > 0 && all.In("session_id").Text() == conversation ? all.In("context_window").In("context_window_size").Number() : 0, 0);

    /// <summary>The kind of plan, and what the models cost when they are paid by use.</summary>
    public (string Plan, IReadOnlyDictionary<string, ClaudePrice> Prices) Account() => Read(settings, static all =>
    {
        var its = all.In("oauthAccount");
        var plan = its.In("organizationType").Text();
        var tier = its.In("userRateLimitTier").Text() is { Length: > 0 } own ? own : its.In("organizationRateLimitTier").Text();
        var times = tier.LastIndexOf('_') is >= 0 and var at && tier[(at + 1)..] is [.. var number, 'x'] && number.All(char.IsAsciiDigit) ? " " + tier[(at + 1)..] : "";
        var prices = new Dictionary<string, ClaudePrice>();
        if (all.In("additionalModelCostsCache") is { ValueKind: JsonValueKind.Object } known)
        {
            foreach (var one in known.EnumerateObject())
            {
                if (ClaudePrice.Read(one.Value) is { } price)
                {
                    prices[one.Name] = price;
                }
            }
        }

        return (plan.StartsWith("claude_", StringComparison.Ordinal) ? Words.Plan(plan["claude_".Length..]) + times : "", (IReadOnlyDictionary<string, ClaudePrice>)prices);
    }, ("", new Dictionary<string, ClaudePrice>()));

    private (DateTimeOffset At, List<Limit> Limits) Known() => new[] { Shared(), Kept(), Status() }.MaxBy(k => k.At);

    private (DateTimeOffset At, List<Limit> Limits) Status()
    {
        List<Limit> found = Read(status, static all => _kinds.SelectMany(kind => all.In("rate_limits").In(kind) is var its && its.In("resets_at").Number() is > 0 and < uint.MaxValue and var resets
            ? Named(kind, its.In("used_percentage").Fraction(), DateTimeOffset.FromUnixTimeSeconds(resets)) : []).ToList(), []);

        // It has no limits before the first answer of a conversation.
        return found.Count == 0 ? (DateTimeOffset.MinValue, []) : (File.GetLastWriteTimeUtc(status), found);
    }

    private (DateTimeOffset At, List<Limit> Limits) Shared() => Read(shared, static all =>
        (all.In("savedAt").Time(), all.In("limits") is not { ValueKind: JsonValueKind.Array } known ? []
            : [.. known.EnumerateArray().Select(l => (JsonElement?)l).SelectMany(l => Named(l.In("kind").Text(), l.In("percentUsed").Fraction(), l.In("resetsAt").Time()))]));

    private (DateTimeOffset At, List<Limit> Limits) Kept() => Read(settings, static all =>
    {
        var kept = all.In("cachedUsageUtilization");

        // It can be from before the user logged in as someone else.
        var (whose, user) = (kept.In("accountUuid").Text(), all.In("oauthAccount").In("accountUuid").Text());
        return whose != user || kept.In("fetchedAtMs").Number() is not (> 0 and < 253_402_300_799_999 and var at) ? (null, [])
            : (DateTimeOffset.FromUnixTimeMilliseconds(at), [.. _kinds.SelectMany(kind =>
                kept.In("utilization").In(kind) is var its ? Named(kind, its.In("utilization").Fraction(), its.In("resets_at").Time()) : [])]);
    });

    private static IEnumerable<Limit> Named(string kind, double? percent, DateTimeOffset? resets)
    {
        var (name, length) = kind switch { "five_hour" => ("the 5-hour limit", TimeSpan.FromHours(5)), "seven_day" => ("this week's limit", TimeSpan.FromDays(7)), _ => ("", default) };
        return name.Length > 0 && percent is { } used && resets is not null ? [new Limit(name, used, resets) { Length = length }] : [];
    }

    /// <summary>A file can be missing, or half written.</summary>
    private static (DateTimeOffset At, List<Limit> Limits) Read(string file, Func<JsonElement?, (DateTimeOffset? At, List<Limit> Limits)> read) =>
        Read<(DateTimeOffset?, List<Limit>)>(file, read, (null, [])) is var (at, limits) ? (at ?? DateTimeOffset.MinValue, limits) : default;

    private static T Read<T>(string file, Func<JsonElement?, T> read, T otherwise)
    {
        try
        {
            if (Json.TryParse(File.ReadAllBytes(file), out var document))
            {
                using (document)
                {
                    return read(document.RootElement);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }

        return otherwise;
    }
}
