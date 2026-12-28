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

namespace RoomTemps;

/// <summary>What a controller measured in its room. Temperatures are in Celsius, whatever its owner reads them in.</summary>
/// <param name="Unit">C or F, as the owner chose in the Sensibo app.</param>
/// <param name="Conditioner">What the air conditioner is set to, or null when that isn't known.</param>
internal sealed record Room(string Id, string Name, double Temperature, double? Humidity, double? FeelsLike, string Unit, Conditioner? Conditioner, DateTimeOffset At, bool IsConnected, ClimateReact? React = null, bool NeedsCleaning = false)
{
    /// <summary>A controller measures every minute or two. What is older than this says nothing about now.</summary>
    private static readonly TimeSpan _old = TimeSpan.FromMinutes(30);

    public bool IsNow(DateTimeOffset now) => IsConnected && now - At <= _old;
}

/// <param name="Target">In Celsius, or null for a mode without one.</param>
/// <param name="Fan">How fast it blows, such as low, or empty.</param>
internal sealed record Conditioner(bool IsOn, string Mode, double? Target, string Fan = "");

/// <summary>What makes Sensibo switch the air conditioner by itself.</summary>
/// <param name="Measures">temperature, feelslike or humidity.</param>
/// <param name="Low">In Celsius or percent.</param>
internal sealed record ClimateReact(bool IsOn, string Measures, double? Low, double? High);

/// <summary>The lowest and highest that a room had on a day, in Celsius.</summary>
internal sealed record Extremes(DateOnly Day, double Low, double High, DateTimeOffset At);

/// <summary>How it is said.</summary>
internal static class Words
{
    public static double ToCelsius(double fahrenheit) => (fahrenheit - 32) / 1.8;

    /// <summary>Such as 23.4°C. <paramref name="unit"/> is C, F or both.</summary>
    public static string Degrees(double celsius, string unit) => unit switch
    {
        "F" => $"{Number(celsius * 1.8 + 32)}°F",
        "both" => $"{Degrees(celsius, "C")} ({Degrees(celsius, "F")})",
        _ => $"{Number(celsius)}°C",
    };

    public static string Ago(TimeSpan time) => time switch
    {
        { TotalMinutes: < 2 } => "just now",
        { TotalHours: < 2 } => $"{(int)time.TotalMinutes} minutes ago",
        { TotalDays: < 2 } => $"{(int)time.TotalHours} hours ago",
        _ => $"{(int)time.TotalDays} days ago",
    };

    public static string Percent(double humidity) => Math.Round(humidity, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + "%";

    /// <summary>Adding nothing makes a zero of what would be minus zero.</summary>
    private static string Number(double value) => (Math.Round(value, 1, MidpointRounding.AwayFromZero) + 0.0).ToString("0.#", CultureInfo.InvariantCulture);

    public static string Of(Conditioner it, string unit)
    {
        var to = it.Target is { } target ? $" to {Degrees(target, unit)}" : "";
        return !it.IsOn ? "off" : it.Mode switch
        {
            "cool" => "cooling" + to,
            "heat" => "heating" + to,
            "dry" => "drying",
            "fan" => "only blowing",
            _ => "on",
        };
    }

    /// <summary>Such as Bedroom is 21°C, between 18°C and 24°C today. The reading of now counts too.</summary>
    public static string Today(string name, double now, Extremes? today, string unit)
    {
        var (low, high) = today is null ? (now, now) : (Math.Min(now, today.Low), Math.Max(now, today.High));
        var (from, to) = (Degrees(low, unit), Degrees(high, unit));
        return $"{name} is {Degrees(now, unit)}" + (from == to ? "" : $", between {from} and {to} today");
    }

    public static string Of(ClimateReact it, string unit)
    {
        string Limit(double value) => it.Measures == "humidity" ? Percent(value) + " humidity" : Degrees(value, unit);
        string[] limits = [it.Low is { } low ? "below " + Limit(low) : "", it.High is { } high ? "above " + Limit(high) : ""];
        return !it.IsOn ? "Climate React off"
            : string.Join(' ', limits.Where(l => l.Length > 0)) is { Length: 0 } ? "Climate React on"
            : $"Climate React on, {(it.Measures == "feelslike" ? "when it feels " : "")}{Join([.. limits.Where(l => l.Length > 0)])}";
    }

    /// <summary>
    /// What is so in each room. Rooms with the same are named together, such as cooling to 25°C in
    /// Attic and Bedroom, and then a comma keeps them apart from the next: , and off in Kitchen.
    /// </summary>
    public static string InRooms(IEnumerable<(string Name, string Text)> all)
    {
        var groups = all.Where(r => r.Text.Length > 0).GroupBy(r => r.Text, r => r.Name).Select(g => (Text: g.Key, Names: g.ToList())).ToList();
        var parts = groups.Select(g => $"{g.Text} in {Join(g.Names)}").ToList();
        return parts.Count > 1 && groups.Any(g => g.Names.Count > 1) ? $"{string.Join(", ", parts.Take(parts.Count - 1))}, and {parts[^1]}" : Join(parts);
    }

    /// <summary>One, one and another, or one, another and a third.</summary>
    public static string Join(IReadOnlyList<string> all) =>
        all.Count < 2 ? string.Concat(all) : $"{string.Join(", ", all.Take(all.Count - 1))} and {all[^1]}";
}
