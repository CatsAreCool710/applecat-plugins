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
using NowPlaying;

namespace MediaControl;

/// <summary>How loud each program is in the volume mixer of Windows.</summary>
internal static class WindowsVolume
{
    /// <summary>The volume of every player that has sound, by its name, and whether it is muted.</summary>
    public static Dictionary<string, (int Volume, bool IsMuted)> Read()
    {
        var all = new Dictionary<string, (int, bool)>(StringComparer.OrdinalIgnoreCase);
        Each((name, its) =>
        {
            if (its.GetMasterVolume(out var volume) >= 0 && its.GetMute(out var isMuted) >= 0)
            {
                all.TryAdd(name, ((int)Math.Round(volume * 100), isMuted));
            }
        });
        return all;
    }

    /// <summary>Changes one or both. False when the player has no sound now.</summary>
    public static bool Change(string player, int? volume, bool? isMuted)
    {
        var isDone = false;
        var nobody = Guid.Empty;
        Each((name, its) =>
        {
            if (name.Equals(player, StringComparison.OrdinalIgnoreCase))
            {
                isDone |= (volume is not { } loud || its.SetMasterVolume(loud / 100f, nobody) >= 0) && (isMuted is not { } mute || its.SetMute(mute, nobody) >= 0);
            }
        });
        return isDone;
    }

    private static void Each(Action<string, ISimpleVolume> look)
    {
        var names = new Dictionary<uint, string>();
        WindowsSound.Each((id, session) =>
        {
            if (!names.TryGetValue(id, out var name))
            {
                names[id] = name = NameOf(id);
            }

            if (name.Length > 0 && session is ISimpleVolume its)
            {
                look(name, its);
            }
        });
    }

    private static string NameOf(uint id)
    {
        try
        {
            using var process = Process.GetProcessById((int)id);
            return process.ProcessName == "Microsoft.Media.Player" ? "Media Player" : WindowsHosts.IsPart(process.ProcessName) ? WindowsHosts.Of(id) : WindowsNames.Of(process.ProcessName + ".exe");
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            // It was closed just now.
            return "";
        }
    }

    [ComImport]
    [Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleVolume
    {
        [PreserveSig]
        int SetMasterVolume(float volume, in Guid context);

        [PreserveSig]
        int GetMasterVolume(out float volume);

        [PreserveSig]
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool isMuted, in Guid context);

        [PreserveSig]
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool isMuted);
    }
}
