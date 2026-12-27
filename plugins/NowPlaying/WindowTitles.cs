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
using System.Text.RegularExpressions;

namespace NowPlaying;

/// <summary>
/// Players that don't tell Windows what they play, but write it in the title of their window.
/// </summary>
internal static partial class WindowTitles
{
    /// <summary>The names of their programs, and how each is called.</summary>
    public static readonly IReadOnlyDictionary<string, string> Players = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["vlc"] = "VLC",
        ["foobar2000"] = "foobar2000",
        ["winamp"] = "Winamp",
        ["wacup"] = "WACUP",
        ["mpv"] = "mpv",
        ["mpvnet"] = "mpv",
        ["smplayer"] = "SMPlayer",
        ["mpc-hc"] = "MPC-HC",
        ["mpc-hc64"] = "MPC-HC",
        ["mpc-be"] = "MPC-BE",
        ["mpc-be64"] = "MPC-BE",
        ["PotPlayer"] = "PotPlayer",
        ["PotPlayer64"] = "PotPlayer",
        ["PotPlayerMini"] = "PotPlayer",
        ["PotPlayerMini64"] = "PotPlayer",
    };

    /// <summary>What plays, going by a title of a window, or null when that isn't in it.</summary>
    public static Playing? Read(string program, string title)
    {
        if (!Players.TryGetValue(program, out var player))
        {
            return null;
        }

        if (player == "foobar2000")
        {
            var its = Foobar().Match(title);
            return !its.Success ? null : new(its.Groups["title"].Value, player)
            {
                Artist = its.Groups["artist"].Value,
                Album = its.Groups["album"].Value,
                Number = int.TryParse(its.Groups["number"].Value, CultureInfo.InvariantCulture, out var number) ? number : 0,
                Type = "music",
            };
        }

        if (player is "Winamp" or "WACUP")
        {
            // It can run the title round and round on the taskbar, with stars where it begins again.
            var start = title.IndexOf("***", StringComparison.Ordinal);
            title = start >= 0 ? title[(start + 3)..].TrimStart() + title[..start] : title.Trim('*', ' ');
            var its = Winamp().Match(title);
            return !its.Success || its.Groups["state"].Value == "Stopped" ? null : FileNames.Track(its.Groups["title"].Value, player) with { Type = "music", IsPlaying = its.Groups["state"].Value != "Paused" };
        }

        // Their own name comes last, in the user's language. A window with only that has nothing open.
        var at = title.LastIndexOf(" - ", StringComparison.Ordinal);
        if (at <= 0 || !IsOf(player, title[(at + 3)..]))
        {
            return null;
        }

        return title[..at].Trim() is { Length: > 0 } name && !name.Equals("No file", StringComparison.Ordinal) ? FileNames.Track(name, player) : null;
    }

    /// <summary>Whether a title has the player's own name in it.</summary>
    public static bool IsOf(string player, string title) => title.Contains(player, StringComparison.OrdinalIgnoreCase)
        || (player == "MPC-HC" && title.Contains("Media Player Classic", StringComparison.OrdinalIgnoreCase));

    // Ann - [Album #03] Title  [foobar2000]
    [GeneratedRegex(@"^(?:(?<artist>.+?) - )?(?:\[(?<album>.+?)(?: CD\d+)?(?: #(?<number>\d+))?\] )?(?<title>.+?)\s+\[foobar2000[^\]]*\]$", RegexOptions.ExplicitCapture)]
    private static partial Regex Foobar();

    // 12. Ann - Title - Winamp [Paused]
    [GeneratedRegex(@"^(\d+\. )?(?<title>.+) - (Winamp|WACUP)( \[(?<state>Paused|Stopped)\])?", RegexOptions.ExplicitCapture)]
    private static partial Regex Winamp();
}
