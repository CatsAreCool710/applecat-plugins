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
/// How much of a Claude plan is used. Claude Code keeps what it knew last in its settings. Its
/// extension plain-usage can keep it in a file as well. Neither is ever started or asked from here.
/// </summary>
/// <param name="shared">The file of plain-usage.</param>
/// <param name="settings">The settings of Claude Code. Besides the limits, only the number of the account is looked at, to know whether they are of the same one.</param>
internal sealed class ClaudeLimits(string shared, string settings)
{
    /// <summary>What was known this long before the last answer is too old to tell.</summary>
    private static readonly TimeSpan _old = TimeSpan.FromHours(1);
    private static readonly string[] _kinds = ["five_hour", "seven_day"];

    public List<Limit> Read(DateTimeOffset now, DateTimeOffset usedAt)
    {
        var known = Known();
        return known.At < usedAt - _old ? [] : [.. known.Limits.Where(l => l.Resets > now).OrderBy(l => l.Resets)];
    }

    private (DateTimeOffset At, List<Limit> Limits) Known() => Shared() is var one && Kept() is var other && one.At >= other.At ? one : other;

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
        var name = kind switch { "five_hour" => "the 5-hour limit", "seven_day" => "this week's limit", _ => "" };
        return name.Length > 0 && percent is { } used && resets is not null ? [new Limit(name, used, resets)] : [];
    }

    /// <summary>A file can be missing, or half written.</summary>
    private static (DateTimeOffset At, List<Limit> Limits) Read(string file, Func<JsonElement?, (DateTimeOffset? At, List<Limit> Limits)> read)
    {
        try
        {
            if (Json.TryParse(File.ReadAllBytes(file), out var document))
            {
                using (document)
                {
                    var (at, limits) = read(document.RootElement);
                    return (at ?? DateTimeOffset.MinValue, limits);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }

        return (DateTimeOffset.MinValue, []);
    }
}
