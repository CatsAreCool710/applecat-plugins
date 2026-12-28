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
internal sealed record Room(string Id, string Name, double Temperature, double? Humidity, double? FeelsLike, string Unit, Conditioner? Conditioner, DateTimeOffset At, bool IsConnected)
{
    /// <summary>A controller measures every minute or two. What is older than this says nothing about now.</summary>
    private static readonly TimeSpan _old = TimeSpan.FromMinutes(30);

    public bool IsNow(DateTimeOffset now) => IsConnected && now - At <= _old;
}

/// <param name="Target">In Celsius, or null for a mode without one.</param>
internal sealed record Conditioner(bool IsOn, string Mode, double? Target);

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
