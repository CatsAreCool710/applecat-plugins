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

using AppleCat.Core;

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
internal sealed record Extremes(DateOnly Day, double Low, double High, DateTimeOffset At)
{
    /// <summary>What is measured now counts too.</summary>
    public Extremes With(double now) => this with { Low = Math.Min(now, Low), High = Math.Max(now, High) };
}

/// <summary>How it is said.</summary>
internal static class Words
{
    public static double ToCelsius(double fahrenheit) => (fahrenheit - 32) / 1.8;

    /// <summary>Such as cooling, or off.</summary>
    public static string Mode(Conditioner it) => !it.IsOn ? "off" : it.Mode switch
    {
        "cool" => "cooling",
        "heat" => "heating",
        "dry" => "drying",
        "fan" => "only blowing",
        _ => "on",
    };

    /// <summary>What it is set to, or nothing while it is off or doesn't aim for a temperature.</summary>
    public static string Target(Conditioner it, string unit) => it is { IsOn: true, Mode: "cool" or "heat", Target: { } target } ? Phrases.Temperature(target, unit) : "";

    /// <summary>Both, such as cooling to 25°C.</summary>
    public static string Of(Conditioner it, string unit) => Target(it, unit) is { Length: > 0 } target ? $"{Mode(it)} to {target}" : Mode(it);

    /// <summary>Such as Bedroom is 21°C, between 18°C and 24°C today.</summary>
    public static string Today(string name, double now, Extremes? today, string unit)
    {
        var it = (today ?? new(default, now, now, default)).With(now);
        var (from, to) = (Phrases.Temperature(it.Low, unit), Phrases.Temperature(it.High, unit));
        return $"{name} is {Phrases.Temperature(now, unit)}" + (from == to ? "" : $", between {from} and {to} today");
    }

    /// <summary>Such as Climate React on, below 20°C and above 26°C.</summary>
    public static string Of(ClimateReact it, string unit)
    {
        string Limit(double value) => it.Measures == "humidity" ? Phrases.Percent(value) + " humidity" : Phrases.Temperature(value, unit);
        string[] limits = [it.Low is { } low ? "below " + Limit(low) : "", it.High is { } high ? "above " + Limit(high) : ""];
        return !it.IsOn ? "Climate React off"
            : Phrases.Join(limits.Where(l => l.Length > 0)) is { Length: > 0 } said ? $"Climate React on, {(it.Measures == "feelslike" ? "when it feels " : "")}{said}"
            : "Climate React on";
    }

    /// <summary>
    /// What is so in each room. Rooms with the same are named together, such as cooling to 25°C in
    /// Attic and Bedroom, and then a comma keeps them apart from the next: , and off in Kitchen.
    /// </summary>
    public static string InRooms(IEnumerable<(string Name, string Text)> all)
    {
        var groups = all.Where(r => r.Text.Length > 0).GroupBy(r => r.Text, r => r.Name).Select(g => (Text: g.Key, Names: g.ToList())).ToList();
        var parts = groups.Select(g => $"{g.Text} in {Phrases.Join(g.Names)}").ToList();
        return parts.Count > 1 && groups.Any(g => g.Names.Count > 1) ? $"{string.Join(", ", parts.Take(parts.Count - 1))}, and {parts[^1]}" : Phrases.Join(parts);
    }
}
