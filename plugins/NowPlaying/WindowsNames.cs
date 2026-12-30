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

namespace NowPlaying;

/// <summary>The names of programs, as people know them.</summary>
internal static class WindowsNames
{
    /// <summary>What a player calls itself to Windows, as a name to read.</summary>
    public static string Of(string id)
    {
        ArgumentNullException.ThrowIfNull(id);

        // An app from the store is Publisher.App_letters!Name, and a program may be Name.exe, Name.more or com.maker.Name.
        var bang = id.LastIndexOf('!');
        var name = id[(bang + 1)..];
        if (bang >= 0)
        {
            var package = id[..bang].Split('_')[0];
            var publisher = package.Split('.')[0];
            if (name.Equals("App", StringComparison.OrdinalIgnoreCase) || name.StartsWith(publisher + ".", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith(package, StringComparison.OrdinalIgnoreCase))
            {
                name = package.Split('.')[^1];
            }
        }

        name = name[(name.LastIndexOf('\\') + 1)..];
        name = name.StartsWith("com.", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name.Split('.')[^1] : name.Split('.')[0];
        return name switch
        {
            _ when WindowTitles.Players.TryGetValue(name, out var known) => known,

            // Firefox goes by a number that it makes from its folder. This is the usual one.
            "308046B0AF4A39CB" => "Firefox",
            "MSEdge" or "msedge" => "Edge",
            "AppleMusicWin" => "Apple Music",
            "AppleTVWin" => "Apple TV",
            "ZuneMusic" => "Media Player",
            "ZuneVideo" => "Movies & TV",
            "PrimeVideo" => "Prime Video",
            "HULUPLUS" => "Hulu",

            // Disney only has letters and digits in the store.
            "37853FC22B2CE" => "Disney+",
            { Length: > 0 } => char.ToUpperInvariant(name[0]) + name[1..],
            _ => "",
        };
    }
}
