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

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using AppleCat.Core;
using NowPlaying;

namespace MediaControl;

/// <summary>
/// A player that Windows itself can't control. Its window gets what a media key would send, or what
/// it takes from other programs, if that is more.
/// </summary>
internal sealed partial class WindowPlayer(nint window, uint process, Playing now, bool isMuted, string mixer) : IPlayer
{
    private const uint Private = 0x400;
    private const uint Command = 0x111;
    private const uint MediaKey = 0x319;

    private bool IsWinamp => now.Player is "Winamp" or "WACUP";

    private bool IsPot => now.Player == "PotPlayer";

    public object Id => (process, window);

    public Playing Now => now;

    public bool IsMuted => isMuted;

    public IReadOnlyList<string> Repeats => ["off", "all"];

    public bool Can(Deed deed) => deed switch
    {
        Deed.Stop => !IsPot,
        Deed.Play or Deed.Pause or Deed.Next or Deed.Previous => true,
        Deed.Seek => (IsWinamp || IsPot) && now.Length > TimeSpan.Zero,
        Deed.Shuffle or Deed.Repeat => IsWinamp,
        Deed.Volume or Deed.Mute => now.Volume is not null,
        _ => false,
    };

    /// <summary>PotPlayer tells other programs how far it is, which its title doesn't.</summary>
    public static Playing Complete(Playing its, nint window) => its.Player != "PotPlayer" ? its : its with
    {
        IsPlaying = WindowsWinamp.Ask(window, 0x5006, 0) is { } state ? state == 2 : its.IsPlaying,
        Length = TimeSpan.FromMilliseconds(Math.Max(0, WindowsWinamp.Ask(window, 0x5002, 0) ?? 0)),
        Position = TimeSpan.FromMilliseconds(Math.Max(0, WindowsWinamp.Ask(window, 0x5004, 0) ?? 0)),
    };

    public Task<bool> DoAsync(Order order) => Task.FromResult(Do(order));

    private bool Do(Order order) => order.Deed switch
    {
        Deed.Volume => WindowsVolume.Change(mixer, order.Volume, null),
        Deed.Mute => WindowsVolume.Change(mixer, null, order.IsOn),
        _ when IsWinamp => TellWinamp(order),
        _ when IsPot => TellPot(order),
        _ when now.Player == "foobar2000" => TellFoobar(order.Deed),
        _ => PressKey(order.Deed),
    };

    private bool TellWinamp(Order order) => order.Deed switch
    {
        Deed.Previous => Send(Command, 40044, 0) is not null,
        // Its pause button goes on again only when it is paused, and not when it is stopped.
        Deed.Play => Send(Command, WindowsWinamp.Ask(window, 0, 104) == 3 ? 40046 : 40045, 0) is not null,
        Deed.Pause => Send(Command, 40046, 0) is not null,
        Deed.Stop => Send(Command, 40047, 0) is not null,
        Deed.Next => Send(Command, 40048, 0) is not null,
        Deed.Seek => Send(Private, (nint)order.Time.TotalMilliseconds, 106) is not null,
        Deed.Shuffle => Send(Private, order.IsOn ? 1 : 0, 252) is not null,
        _ => order.Repeat != "track" && Send(Private, order.Repeat == "all" ? 1 : 0, 253) is not null,
    };

    private bool TellPot(Order order) => order.Deed switch
    {
        Deed.Play => Send(Private, 0x5007, 2) is not null,
        Deed.Pause => Send(Private, 0x5007, 1) is not null,
        Deed.Next => Send(Private, 0x5008, 1) is not null,
        Deed.Previous => Send(Private, 0x5008, 0) is not null,
        Deed.Seek => Send(Private, 0x5005, (nint)order.Time.TotalMilliseconds) is not null,
        _ => false,
    };

    /// <summary>It is told by starting it again, which hands this on to the one that runs.</summary>
    private bool TellFoobar(Deed deed)
    {
        var what = deed switch { Deed.Play => "/play", Deed.Pause => "/pause", Deed.Stop => "/stop", Deed.Next => "/next", _ => "/prev" };
        try
        {
            using var its = Process.GetProcessById((int)process);
            if (its.MainModule?.FileName is not { } file || Programs.Find(file) is not { } program)
            {
                return false;
            }

            using var started = Process.Start(new ProcessStartInfo(program, [what]) { UseShellExecute = false });
            return started is not null;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or ArgumentException)
        {
            // It was closed just now, or runs with more rights than AppleCat.
            return false;
        }
    }

    /// <summary>
    /// As if the key was pressed in its window. A player says whether it took it. Each gets only the keys
    /// that it knows, since Windows would give any other to whatever else plays.
    /// </summary>
    private bool PressKey(Deed deed)
    {
        var hasBoth = now.Player is "VLC" or "mpv";
        var key = deed switch
        {
            Deed.Next => 11,
            Deed.Previous => 12,
            Deed.Stop => 13,
            Deed.Play when hasBoth => 46,
            Deed.Pause when hasBoth => 47,
            _ => 14,
        };
        return Send(MediaKey, window, key << 16) is not null and not 0;
    }

    /// <summary>What it answers, or null when it is gone or hangs.</summary>
    private nint? Send(uint message, nint first, nint second)
    {
        const uint NotHung = 2;
        return SendMessageTimeout(window, message, first, second, NotHung, 500, out var answer) != 0 ? answer : null;
    }

    [LibraryImport("user32", EntryPoint = "SendMessageTimeoutW")]
    private static partial nint SendMessageTimeout(nint window, uint message, nint first, nint second, uint flags, uint patience, out nint answer);
}
