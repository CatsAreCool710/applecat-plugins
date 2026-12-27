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

using System.Runtime.InteropServices;

namespace NowPlaying;

/// <summary>Asks Windows about sound.</summary>
internal static class WindowsSound
{
    private const int Output = 0;

    /// <summary>
    /// Whether each of these programs plays sound now. One that isn't in the answer has no sound at all,
    /// so that nobody can tell. A title is the same while a player is paused.
    /// </summary>
    public static Dictionary<uint, bool> Heard(IEnumerable<uint> programs)
    {
        const int IsActive = 1;
        var all = new Dictionary<uint, bool>();
        var wanted = programs.ToHashSet();
        Each((id, session) =>
        {
            if (wanted.Contains(id) && ((ISession)session).GetState(out var state) >= 0)
            {
                all[id] = all.GetValueOrDefault(id) || state == IsActive;
            }
        });
        return all;
    }

    /// <summary>Goes through every program that has sound, with what Windows knows it by.</summary>
    public static void Each(Action<uint, object> look)
    {
        try
        {
            const int IsActive = 1;
            var devices = (IDevices)(object)new DeviceList();
            if (devices.EnumAudioEndpoints(Output, IsActive, out var outputs) < 0 || outputs.GetCount(out var count) < 0)
            {
                return;
            }

            for (var i = 0u; i < count; i++)
            {
                var kind = typeof(ISessionManager).GUID;
                if (outputs.Item(i, out var device) < 0 || device.Activate(kind, AnyContext, 0, out var made) < 0
                    || ((ISessionManager)made).GetSessionEnumerator(out var sessions) < 0 || sessions.GetCount(out var many) < 0)
                {
                    continue;
                }

                for (var j = 0; j < many; j++)
                {
                    if (sessions.GetSession(j, out var session) >= 0 && session.GetProcessId(out var id) >= 0)
                    {
                        look(id, session);
                    }
                }
            }
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            // Sound is turned off in Windows, or was just now.
        }
    }

    /// <summary>How loud Windows is, in percent, or null when that can't be told.</summary>
    public static int? Volume()
    {
        try
        {
            const int Usual = 1;
            var devices = (IDevices)(object)new DeviceList();
            return devices.GetDefaultAudioEndpoint(Output, Usual, out var device) >= 0 && device.Activate(typeof(IVolume).GUID, AnyContext, 0, out var made) >= 0
                && ((IVolume)made).GetMasterVolumeLevelScalar(out var volume) >= 0 ? (int)Math.Round(volume * 100) : null;
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            return null;
        }
    }

    private const uint AnyContext = 23;

    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private sealed class DeviceList;

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevices
    {
        [PreserveSig]
        int EnumAudioEndpoints(int flow, int state, out IDeviceItems devices);

        [PreserveSig]
        int GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
    }

    [ComImport]
    [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceItems
    {
        [PreserveSig]
        int GetCount(out uint count);

        [PreserveSig]
        int Item(uint number, out IDevice device);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        [PreserveSig]
        int Activate(in Guid kind, uint context, nint options, [MarshalAs(UnmanagedType.IUnknown)] out object made);
    }

    [ComImport]
    [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessionManager
    {
        // Those before the one that is used have to be there, to keep the order.
        [PreserveSig]
        int GetAudioSessionControl(nint group, uint flags, out nint control);

        [PreserveSig]
        int GetSimpleAudioVolume(nint group, uint flags, out nint volume);

        [PreserveSig]
        int GetSessionEnumerator(out ISessionItems sessions);
    }

    [ComImport]
    [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessionItems
    {
        [PreserveSig]
        int GetCount(out int count);

        [PreserveSig]
        int GetSession(int number, out ISession session);
    }

    [ComImport]
    [Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISession
    {
        [PreserveSig]
        int GetState(out int state);

        [PreserveSig]
        int GetDisplayName(out nint name);

        [PreserveSig]
        int SetDisplayName(nint name, nint context);

        [PreserveSig]
        int GetIconPath(out nint path);

        [PreserveSig]
        int SetIconPath(nint path, nint context);

        [PreserveSig]
        int GetGroupingParam(out Guid group);

        [PreserveSig]
        int SetGroupingParam(nint group, nint context);

        [PreserveSig]
        int RegisterAudioSessionNotification(nint events);

        [PreserveSig]
        int UnregisterAudioSessionNotification(nint events);

        [PreserveSig]
        int GetSessionIdentifier(out nint name);

        [PreserveSig]
        int GetSessionInstanceIdentifier(out nint name);

        [PreserveSig]
        int GetProcessId(out uint process);
    }

    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVolume
    {
        [PreserveSig]
        int RegisterControlChangeNotify(nint events);

        [PreserveSig]
        int UnregisterControlChangeNotify(nint events);

        [PreserveSig]
        int GetChannelCount(out uint count);

        [PreserveSig]
        int SetMasterVolumeLevel(float decibels, nint context);

        [PreserveSig]
        int SetMasterVolumeLevelScalar(float volume, nint context);

        [PreserveSig]
        int GetMasterVolumeLevel(out float decibels);

        [PreserveSig]
        int GetMasterVolumeLevelScalar(out float volume);
    }
}
