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

using System.Globalization;

namespace AiUsage;

/// <summary>How much of an allowance is used, and when it starts again.</summary>
/// <param name="Name">What it is called in a sentence, such as "this week's limit".</param>
public sealed record Limit(string Name, double Percent, DateTimeOffset? Resets);

/// <summary>What one AI tool says about its use on this computer.</summary>
/// <param name="Tokens">What it read for the first time and wrote today.</param>
/// <param name="Repeated">What it read again today from what it had kept, which counts for much less.</param>
/// <param name="UsedAt">When it last answered.</param>
public sealed record Usage(string Agent, string Model, long Tokens, long Repeated, IReadOnlyList<Limit> Limits, DateTimeOffset UsedAt);

/// <summary>Something that knows the use of one AI tool. It is asked by one thread at a time.</summary>
internal interface IAgent
{
    /// <summary>What the user types for it.</summary>
    string Id { get; }

    string Name { get; }

    /// <summary>Its use up to now, or null when it wasn't used in the last days.</summary>
    /// <param name="mayAsk">Whether the tool may be started to tell what it hasn't written down.</param>
    Usage? Read(DateTimeOffset now, bool mayAsk = false);
}

/// <summary>Writes it all in words.</summary>
internal static class Words
{
    public static string Of(IReadOnlyList<Limit> limits) =>
        string.Join(" and ", limits.Select(l => $"{Math.Round(l.Percent).ToString(CultureInfo.InvariantCulture)}% of {l.Name}"));

    /// <summary>950, 12.4K or 3.1M.</summary>
    public static string Of(long tokens) => tokens switch
    {
        <= 0 => "",
        < 1000 => tokens.ToString(CultureInfo.InvariantCulture),
        < 999_950 => (tokens / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + "K",
        _ => (tokens / 1_000_000.0).ToString("0.#", CultureInfo.InvariantCulture) + "M",
    };

    /// <summary>A length of time, which is the same for others wherever they live.</summary>
    public static string Of(TimeSpan time)
    {
        static string Count(double number, string word) => $"{(int)number} {word}{((int)number == 1 ? "" : "s")}";
        return time.TotalMinutes < 1 ? "a moment" : time.TotalHours < 1 ? Count(time.TotalMinutes, "minute")
            : time.TotalDays < 1 ? Count(time.TotalHours, "hour") : Count(time.TotalDays, "day");
    }

    /// <summary>claude-opus-5-6 as Opus 5.6. The names of others are left as they are.</summary>
    public static string Model(string id)
    {
        var parts = id.Split('-');
        if (parts is not ["claude", var name, ..] || name.Length == 0 || !char.IsAsciiLetter(name[0]))
        {
            return id;
        }

        // A date can follow the version.
        var version = parts.Skip(2).TakeWhile(p => p.Length is 1 or 2 && p.All(char.IsAsciiDigit));
        return $"{char.ToUpperInvariant(name[0])}{name[1..]} {string.Join('.', version)}".TrimEnd();
    }
}
