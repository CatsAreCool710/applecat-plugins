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

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace NowPlaying;

/// <summary>Looks through the windows of players that Windows itself knows nothing of.</summary>
internal static partial class WindowsTitles
{
    /// <summary>What they have open, without those that are known already.</summary>
    public static IReadOnlyList<Playing> Ask(IReadOnlyCollection<string> known) => [.. Find(known, takesIdle: false).Select(f => f.Its)];

    /// <summary>
    /// The same with the window and process of each. <paramref name="takesIdle"/> includes those that
    /// have nothing open, without a title.
    /// </summary>
    public static IReadOnlyList<(nint Window, uint Process, Playing Its)> Find(IReadOnlyCollection<string> known, bool takesIdle)
    {
        var programs = new Dictionary<uint, string>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (WindowTitles.Players.TryGetValue(process.ProcessName, out var player) && !known.Contains(player, StringComparer.OrdinalIgnoreCase))
                {
                    programs[(uint)process.Id] = process.ProcessName;
                }
            }
        }

        if (programs.Count == 0)
        {
            return [];
        }

        // Also those that aren't shown, since a player can be only an icon beside the clock.
        var found = new Dictionary<uint, (nint Window, Playing Its)>();
        var idle = new Dictionary<uint, (nint Window, Playing Its)>();
        EnumWindows(
            (window, data) =>
            {
                _ = GetWindowThreadProcessId(window, out var id);
                if (!programs.TryGetValue(id, out var program) || found.ContainsKey(id) || Title(window) is not { Length: > 0 } title)
                {
                    return true;
                }

                var player = WindowTitles.Players[program];
                var isWinamp = player is "Winamp" or "WACUP";
                if (WindowTitles.Read(program, title) is { } playing)
                {
                    found[id] = (window, isWinamp ? WindowsWinamp.Complete(playing, window, id) : playing);
                }
                else if (takesIdle && !idle.ContainsKey(id) && (isWinamp ? WindowsWinamp.IsMain(window) : WindowTitles.IsOf(player, title)))
                {
                    idle[id] = (window, new("", player) { IsPlaying = false });
                }

                return true;
            },
            0);
        foreach (var (id, its) in idle)
        {
            found.TryAdd(id, its);
        }

        if (found.Count == 0)
        {
            return [];
        }

        var isHeard = WindowsSound.Heard(found.Keys);
        return [.. found.Select(f => (f.Value.Window, f.Key, f.Value.Its with { IsPlaying = f.Value.Its.IsPlaying && isHeard.GetValueOrDefault(f.Key, true) })).OrderByDescending(p => p.Item3.IsPlaying)];
    }

    /// <summary>The windows of these programs that have a text in their title, with the program of each.</summary>
    public static IReadOnlyList<(nint Window, uint Program)> Titled(IReadOnlyCollection<uint> programs, string text)
    {
        var found = new List<(nint, uint)>();
        EnumWindows(
            (window, data) =>
            {
                _ = GetWindowThreadProcessId(window, out var id);
                if (programs.Contains(id) && Title(window).Contains(text, StringComparison.CurrentCultureIgnoreCase))
                {
                    found.Add((window, id));
                }

                return true;
            },
            0);
        return found;
    }

    private static unsafe string Title(nint window)
    {
        // This never waits for a program that hangs, since Windows keeps the titles itself.
        Span<char> text = stackalloc char[1024];
        fixed (char* at = text)
        {
            return new(text[..GetWindowText(window, at, text.Length)]);
        }
    }

    private delegate bool OnWindow(nint window, nint data);

    [DllImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(OnWindow each, nint data);

    [LibraryImport("user32")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint process);

    [LibraryImport("user32", EntryPoint = "GetWindowTextW")]
    private static unsafe partial int GetWindowText(nint window, char* text, int length);
}
