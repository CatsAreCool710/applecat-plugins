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

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.CSharp.RuntimeBinder;

namespace NowPlaying;

/// <summary>
/// The address of the page that plays something. Windows isn't told it, so the browser is asked for
/// it as a screen reader asks. Only the tab that a window shows can be asked for, and only one with
/// the title of what plays is.
/// </summary>
internal static partial class WindowsBrowsers
{
    private const uint Client = 0xFFFFFFFC;

    /// <summary>From a window of Firefox to the page in it.</summary>
    private const int Embeds = 0x1009;

    /// <summary>What was found before, for when another tab is shown while it plays on.</summary>
    private static readonly ConcurrentDictionary<(string Player, string Track), string> _known = new();

    private static readonly string[] _firefoxes = ["firefox", "zen", "librewolf", "waterfox", "floorp"];
    private static readonly string[] _chromiums = ["chrome", "brave", "msedge", "vivaldi", "opera", "chromium", "thorium", "arc"];

    /// <summary>The address, or nothing when it can't be known.</summary>
    public static string AddressOf(Playing playing)
    {
        var key = (playing.Player, playing.Track);
        if (_known.TryGetValue(key, out var known))
        {
            return known;
        }

        var found = playing.Title.Length == 0 ? "" : Find(playing);
        if (found.Length > 0)
        {
            if (_known.Count > 100)
            {
                _known.Clear();
            }

            _known[key] = found;
        }

        return found;
    }

    /// <summary>Whether something plays in this browser. The kin of Firefox go by a number that comes from their folder.</summary>
    internal static bool IsPlayer(string player, string program) =>
        Players.Name(program).Equals(player, StringComparison.OrdinalIgnoreCase)
        || (_firefoxes.Contains(program, StringComparer.OrdinalIgnoreCase) && player.Length == 16 && player.All(char.IsAsciiHexDigit));

    private static string Find(Playing playing)
    {
        var programs = new Dictionary<uint, bool>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                var isFirefox = _firefoxes.Contains(process.ProcessName, StringComparer.OrdinalIgnoreCase);
                if ((isFirefox || _chromiums.Contains(process.ProcessName, StringComparer.OrdinalIgnoreCase)) && IsPlayer(playing.Player, process.ProcessName))
                {
                    programs[(uint)process.Id] = isFirefox;
                }
            }
        }

        if (programs.Count == 0)
        {
            return "";
        }

        foreach (var (window, program) in WindowsTitles.Titled(programs.Keys, playing.Title))
        {
            try
            {
                if (Page(window, programs[program]) is { } page && WebAddresses.Clean((string?)page.accValue(0) ?? "") is { Length: > 0 } address)
                {
                    return address;
                }
            }
            catch (Exception e) when (e is COMException or RuntimeBinderException or InvalidCastException or NotImplementedException or ArgumentException)
            {
                // It has no page, or closed just now.
            }
        }

        return "";
    }

    private static dynamic? Page(nint window, bool isFirefox)
    {
        if (isFirefox)
        {
            return Ask(window) is { } root ? root.accNavigate(Embeds, 0) : null;
        }

        // Each page of the others has a window of its own, and only that of the tab in front is shown.
        for (nint page = 0; (page = FindWindowEx(window, page, "Chrome_RenderWidgetHostHWND", null)) != 0;)
        {
            if (IsWindowVisible(page))
            {
                return Ask(page);
            }
        }

        return null;
    }

    private static dynamic? Ask(nint window)
    {
        var kind = new Guid("00020400-0000-0000-C000-000000000046"); // IDispatch
        return !IsHungAppWindow(window) && AccessibleObjectFromWindow(window, Client, ref kind, out var found) == 0 ? found : null;
    }

    [DllImport("oleacc")]
    private static extern int AccessibleObjectFromWindow(nint window, uint what, ref Guid kind, [MarshalAs(UnmanagedType.IDispatch)] out object? found);

    [LibraryImport("user32", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowEx(nint parent, nint after, string kind, string? title);

    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsHungAppWindow(nint window);
}
