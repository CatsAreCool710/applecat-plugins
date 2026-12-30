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
using AppleCat.Core;

namespace AiUsage;

/// <summary>How much of an allowance is used, and when it starts again.</summary>
/// <param name="Name">What it is called in a sentence, such as "this week's limit".</param>
public sealed record Limit(string Name, double Percent, DateTimeOffset? Resets)
{
    /// <summary>The time that it is for, such as 5 hours.</summary>
    public TimeSpan Length { get; init; }
}

/// <summary>Tokens of one answer, or of several.</summary>
/// <param name="Read">What it read for the first time.</param>
/// <param name="Thinking">The part of what it wrote that was thinking.</param>
/// <param name="Repeated">What it read again from what it had kept, which counts for much less.</param>
public readonly record struct Count(long Read, long Written, long Thinking, long Repeated)
{
    public long Tokens => Read + Written;

    public static Count operator +(Count one, Count other) => new(one.Read + other.Read, one.Written + other.Written, one.Thinking + other.Thinking, one.Repeated + other.Repeated);

    public static Count operator -(Count one, Count other) => new(one.Read - other.Read, one.Written - other.Written, one.Thinking - other.Thinking, one.Repeated - other.Repeated);

    public static Count Add(Count one, Count other) => one + other;

    public static Count Subtract(Count one, Count other) => one - other;
}

/// <summary>What several answers took.</summary>
/// <param name="Cost">What they would cost in dollars if they were paid by use, or null without all the prices.</param>
public readonly record struct Share(Count Count, int Answers, double? Cost)
{
    public static Share operator +(Share one, Share other) => new(one.Count + other.Count, one.Answers + other.Answers,
        one.Answers == 0 ? other.Cost : other.Answers == 0 ? one.Cost : one.Cost + other.Cost);

    public static Share Add(Share one, Share other) => one + other;
}

/// <summary>What one AI tool says about its use on this computer.</summary>
/// <param name="Model">The one that the user talks with, and not that of a helper.</param>
/// <param name="Own">What it took today for what it answered itself.</param>
/// <param name="Helpers">What the helpers that it started took today.</param>
/// <param name="UsedAt">When it last answered.</param>
public sealed record Usage(string Agent, string Model, Share Own, Share Helpers, IReadOnlyList<Limit> Limits, DateTimeOffset UsedAt)
{
    /// <summary>How hard it was told to think, such as high.</summary>
    public string Effort { get; init; } = "";

    /// <summary>What the user pays for, such as Pro.</summary>
    public string Plan { get; init; } = "";

    /// <summary>How many tokens the last conversation has in it now.</summary>
    public long Context { get; init; }

    /// <summary>How many it can have, or 0 when that isn't known.</summary>
    public long Window { get; init; }

    public Share Today => Own + Helpers;

    /// <summary>In how many conversations it was used today.</summary>
    public int Conversations { get; init; }

    /// <summary>What the last conversation took today without its helpers.</summary>
    public Count Conversation { get; init; }

    /// <summary>What its helpers took in that conversation today.</summary>
    public Count ConversationHelpers { get; init; }

    /// <summary>Every model that answered today, the one with the most answers first.</summary>
    public IReadOnlyList<string> Models { get; init; } = [];

    /// <summary>How long it worked today: the time between answers, without breaks.</summary>
    public TimeSpan Worked { get; init; }

    /// <summary>How often it ran a command, read a file or used another tool today.</summary>
    public int Tools { get; init; }

    /// <summary>How often it searched the web today.</summary>
    public int Searches { get; init; }

    /// <summary>How often a conversation got too long today, and was made shorter.</summary>
    public int Shortened { get; init; }

    /// <summary>The version of the tool.</summary>
    public string Version { get; init; } = "";
}

/// <summary>Something that knows the use of one AI tool. It is asked by one thread at a time.</summary>
internal interface IAgent
{
    /// <summary>What the user types for it.</summary>
    string Id { get; }

    string Name { get; }

    /// <summary>What its program is called while it runs.</summary>
    string Program { get; }

    /// <summary>Its use up to now, or null when it wasn't used in the last days.</summary>
    Usage? Read(DateTimeOffset now);
}

/// <summary>Writes it all in words.</summary>
internal static class Words
{
    public static string Of(IReadOnlyList<Limit> limits) =>
        string.Join(" and ", limits.Select(l => $"{Math.Round(l.Percent).ToString(CultureInfo.InvariantCulture)}% of {l.Name}"));

    public static string Left(IReadOnlyList<Limit> limits) =>
        string.Join(" and ", limits.Select(l => $"{Math.Max(0, 100 - Math.Round(l.Percent)).ToString(CultureInfo.InvariantCulture)}% of {l.Name}"));

    /// <summary>46% of 1M, or only the number when it isn't known how many there can be.</summary>
    public static string Context(Usage usage) => usage.Context <= 0 ? ""
        : usage.Window >= usage.Context ? $"{Math.Round(100.0 * usage.Context / usage.Window).ToString(CultureInfo.InvariantCulture)}% of {Of(usage.Window)}" : $"{Of(usage.Context)} tokens";

    public static string Cost(double? dollars) => dollars switch
    {
        null or <= 0 => "",
        < 0.01 => "under $0.01",
        < 100 => "$" + dollars.Value.ToString("0.00", CultureInfo.InvariantCulture),
        _ => "$" + dollars.Value.ToString("#,0", CultureInfo.InvariantCulture),
    };

    /// <summary>pro as Pro.</summary>
    public static string Plan(string id) => string.Join(' ', id.Split('_', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0]) + w[1..]));

    /// <summary>How long was worked at these times. After 5 minutes without anything there was a break.</summary>
    public static TimeSpan Worked(IEnumerable<DateTimeOffset> times)
    {
        var (sum, before) = (TimeSpan.Zero, (DateTimeOffset?)null);
        foreach (var time in times.Order())
        {
            sum += before is { } then && time - then <= TimeSpan.FromMinutes(5) ? time - then : TimeSpan.Zero;
            before = time;
        }

        return sum;
    }

    /// <summary>2 hours 5 minutes.</summary>
    public static string Time(TimeSpan time)
    {
        var (hours, minutes) = ((int)time.TotalHours, time.Minutes);
        return string.Join(' ', new[] { Count(hours, "hour"), Count(minutes, "minute") }.Where(p => p.Length > 0));
    }

    /// <summary>1 answer, 5,445 answers, or nothing for none.</summary>
    public static string Count(int count, string word) => count > 0 ? Phrases.Count(count, word) : "";

    public static string Percent(double part) => Phrases.Percent(part);

    /// <summary>All digits: 12,430.</summary>
    public static string Full(long tokens) => tokens > 0 ? tokens.ToString("#,0", CultureInfo.InvariantCulture) : "";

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
        return time.TotalMinutes < 1 ? "a moment" : time.TotalHours < 1 ? Count((int)time.TotalMinutes, "minute")
            : time.TotalHours < 48 ? Count((int)time.TotalHours, "hour") : Count((int)time.TotalDays, "day");
    }

    /// <summary>claude-opus-5-6 as Opus 5.6. The names of others are left as they are.</summary>
    public static string Model(string id)
    {
        var model = id.Split('@', 2)[0];
        var parts = (model.EndsWith("[1m]", StringComparison.OrdinalIgnoreCase) ? model[..^4] : model).Split('-');
        if (parts is not ["claude", var name, ..] || name.Length == 0 || !char.IsAsciiLetter(name[0]))
        {
            return id;
        }

        // A date can follow the version.
        var version = parts.Skip(2).TakeWhile(p => p.Length is 1 or 2 && p.All(char.IsAsciiDigit));
        return $"{char.ToUpperInvariant(name[0])}{name[1..]} {string.Join('.', version)}".TrimEnd();
    }
}
