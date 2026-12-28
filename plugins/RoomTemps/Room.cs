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
