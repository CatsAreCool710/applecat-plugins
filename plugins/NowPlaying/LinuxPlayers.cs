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

using Tmds.DBus.Protocol;

namespace NowPlaying;

/// <summary>Asks the players themselves, and on Linux reads the files that they play for the rest.</summary>
internal static class Players
{
    private static MacPlaying? _mac;

    /// <summary>Gets ready for as long as the plugin runs.</summary>
    public static void Start() => _mac = OperatingSystem.IsMacOS() ? new() : null;

    public static void Stop()
    {
        _mac?.Dispose();
        _mac = null;
    }

    /// <summary>Has the system ask the user what it must before players can be asked. Only for when the user wants to know what plays.</summary>
    public static Task AllowAsync() => _mac is { } mac ? Task.Run(mac.AllowAsync) : Task.CompletedTask;

    /// <summary>Why nothing is known to play, when there is a reason.</summary>
    public static string WhyNot() => _mac?.WhyNot() ?? "";

    /// <summary>The players tell it themselves here.</summary>
    public static string AddressOf(Playing playing) => playing.Address;

    /// <summary>By its whole address, or else by the title that some sites give to what they play.</summary>
    public static string SiteOf(Playing playing) => WebSites.IsName(playing.Player) ? "" : playing.Site;

    public static Task<IReadOnlyList<Playing>> AskAsync() => _mac?.AskAsync() ?? AskAsync(DBusAddress.Session);

    /// <summary>What every player has open, on the bus with this address.</summary>
    internal static async Task<IReadOnlyList<Playing>> AskAsync(string? address) =>
        await Task.WhenAll((await LinuxBus.FindAsync(address, takesStopped: false).ConfigureAwait(false)).Select(p => AudioFiles.CompleteAsync(p.Its))).ConfigureAwait(false);
}
