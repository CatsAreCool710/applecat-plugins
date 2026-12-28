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
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace SystemInfo;

// What is connected to the computer, by name, and what else only Windows itself can be asked.
internal sealed partial class WindowsComputer
{
    // ---- What it starts and works with.

    public override string BootMode => GetFirmwareType(out var kind) ? kind switch { 1 => "BIOS", 2 => "UEFI", _ => "" } : "";

    public override string SecurityChip
    {
        get
        {
            var about = new uint[4];
            about[0] = 1;
            try
            {
                return Tbsi_GetDeviceInfo(16, about) != 0 ? "" : about[1] switch { 1 => "1.2", 2 => "2.0", _ => "" };
            }
            catch (DllNotFoundException)
            {
                return "";
            }
        }
    }

    public override (int Fast, int Saving) CoreKinds
    {
        get
        {
            const int OfCore = 0;
            var length = 0;
            _ = GetLogicalProcessorInformationEx(OfCore, null, ref length);
            var all = new byte[length];
            if (!GetLogicalProcessorInformationEx(OfCore, all, ref length))
            {
                return default;
            }

            // The higher its class, the faster a core is.
            var classes = new SortedDictionary<byte, int>();
            for (var at = 0; at + 16 <= length && BitConverter.ToInt32(all, at + 4) is > 0 and var size; at += size)
            {
                classes[all[at + 9]] = classes.GetValueOrDefault(all[at + 9]) + 1;
            }

            return classes.Count < 2 ? default : (classes.Last().Value, classes.SkipLast(1).Sum(c => c.Value));
        }
    }

    public override (int Threads, int Handles) Running()
    {
        var about = new byte[104];
        BitConverter.TryWriteBytes(about, about.Length);
        return GetPerformanceInfo(about, (uint)about.Length) ? (BitConverter.ToInt32(about, 96), BitConverter.ToInt32(about, 88)) : default;
    }

    public override (double Read, double Written)? DriveSpeed() => _counters.Read() is { DriveRead: { } read, DriveWritten: { } written } ? (read, written) : null;

    // ---- The screen.

    public override string Hdr()
    {
        const uint OnlyActive = 2;
        if (GetDisplayConfigBufferSizes(OnlyActive, out var paths, out var modes) != 0)
        {
            return "";
        }

        const int SizeOfPath = 72;
        const int SizeOfMode = 64;
        var (all, others) = (new byte[paths * SizeOfPath], new byte[modes * SizeOfMode]);
        if (QueryDisplayConfig(OnlyActive, ref paths, all, ref modes, others, 0) != 0)
        {
            return "";
        }

        var can = false;
        for (var i = 0; i < paths; i++)
        {
            // The newer question tells HDR from a screen that only has more colors.
            var screen = all.AsSpan((i * SizeOfPath) + 20, 12);
            if (Asked(15, 36, screen) is { } about)
            {
                if (BitConverter.ToInt32(about, 32) == 2)
                {
                    return "on";
                }

                can |= (about[20] & 16) != 0;
            }
            else if (Asked(9, 32, screen) is { } older)
            {
                if ((older[20] & 2) != 0)
                {
                    return "on";
                }

                can |= (older[20] & 1) != 0;
            }
        }

        return can ? "off" : "";

        static byte[]? Asked(int question, int size, ReadOnlySpan<byte> screen)
        {
            var about = new byte[size];
            BitConverter.TryWriteBytes(about, question);
            BitConverter.TryWriteBytes(about.AsSpan(4), size);
            screen.CopyTo(about.AsSpan(8));
            return DisplayConfigGetDeviceInfo(about) == 0 ? about : null;
        }
    }

    public override int? Brightness()
    {
        const uint QueryBrightness = 0x230498;
        const uint Read = 0x80000000;
        using var screen = CreateFile(@"\\.\LCD", Read, FileShare.ReadWrite, 0, FileMode.Open, 0, 0);
        var levels = new byte[3];
        return !screen.IsInvalid && Ask(screen, QueryBrightness, [], levels) && (levels[0] == 2 ? levels[2] : levels[1]) is <= 100 and var level ? level : null;
    }

    // ---- What is connected.

    public override IReadOnlyList<string> Cameras() => NamesOf(new("e5323777-f976-4f5b-9b55-b94699c46e44"));

    public override IReadOnlyList<string> Bluetooth() => NamesOf(new("0850302a-b344-4fda-9be9-90576b8d46f0"));

    public override IReadOnlyList<string> NeuralProcessors()
    {
        // These have no interface of their own, only a class.
        const string Class = "{f01a9d53-3ff6-48d2-9f97-c8a7004be10c}";
        const uint PresentOfClass = 0x300;
        if (CM_Get_Device_ID_List_Size(out var length, Class, PresentOfClass) != 0 || length <= 1)
        {
            return [];
        }

        var ids = new char[length];
        return CM_Get_Device_ID_List(Class, ids, length, PresentOfClass) != 0 ? []
            : [.. new string(ids).Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(NameOf).Where(n => n.Length > 0).Distinct()];
    }

    public override IReadOnlyList<string> Keyboards() => Inputs(6);

    public override IReadOnlyList<string> Mice() => Inputs(2);

    public override IReadOnlyList<string> Controllers() => Inputs(4, 5);

    /// <summary>What people type and point with, by the name that it has in itself. Windows calls all of them the same.</summary>
    private static List<string> Inputs(params ushort[] uses)
    {
        // Such as \\?\HID#VID_1038&PID_1642&MI_01#... A keyboard keeps its name to itself, but another part of the same device tells it.
        static string DeviceOf(string path) => path.Split('#') is [_, var id, ..] && id.Split('&') is [var maker, var product, ..] ? $"{maker}&{product}" : path;
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var wanted = new List<string>();
        foreach (var path in Interfaces(new("4d1e55b2-f16f-11cf-88cb-001111000030")))
        {
            // Without asking to read, so that nothing typed there ever comes here.
            using var device = CreateFile(path, 0, FileShare.ReadWrite, 0, FileMode.Open, 0, 0);
            if (device.IsInvalid)
            {
                continue;
            }

            if (Named(Written(device, HidD_GetManufacturerString), Written(device, HidD_GetProductString)) is { Length: > 0 } name)
            {
                names.TryAdd(DeviceOf(path), name);
            }

            if (IsFor(device, uses))
            {
                wanted.Add(DeviceOf(path));
            }
        }

        return [.. wanted.Select(d => names.GetValueOrDefault(d, "")).Where(n => n.Length > 0).Distinct()];
    }

    private static bool IsFor(Microsoft.Win32.SafeHandles.SafeFileHandle device, ushort[] uses)
    {
        if (!HidD_GetPreparsedData(device, out var about))
        {
            return false;
        }

        try
        {
            const int Success = 0x110000;
            const ushort Desktop = 1;
            var can = new ushort[64];
            return HidP_GetCaps(about, can) == Success && can[1] == Desktop && uses.Contains(can[0]);
        }
        finally
        {
            _ = HidD_FreePreparsedData(about);
        }
    }

    private static string Written(Microsoft.Win32.SafeHandles.SafeFileHandle device, Func<Microsoft.Win32.SafeHandles.SafeFileHandle, byte[], uint, bool> ask)
    {
        var text = new byte[254];
        return ask(device, text, (uint)text.Length) ? Encoding.Unicode.GetString(text).Split('\0')[0].Trim() : "";
    }

    private static List<string> NamesOf(Guid kind) => [.. Interfaces(kind).Select(p => p.Split('#') is [var first, var id, var one, ..] && first.Length > 4 ? NameOf($@"{first[4..]}\{id}\{one}") : "")
        .Where(n => n.Length > 0).Distinct()];

    /// <summary>What Windows calls a device, by its place in the registry.</summary>
    private static string NameOf(string id)
    {
        var place = @"SYSTEM\CurrentControlSet\Enum\" + id;

        // Such as @usb.inf,%name%;USB Camera, of which the last part is the name.
        var name = Machine(place, "FriendlyName") as string ?? Machine(place, "DeviceDesc") as string ?? "";
        return name[(name.LastIndexOf(';') + 1)..].Trim();
    }

    /// <summary>All that are connected now of a kind, as paths to open them with.</summary>
    private static string[] Interfaces(Guid kind)
    {
        if (CM_Get_Device_Interface_List_Size(out var length, kind, null, 0) != 0 || length <= 1)
        {
            return [];
        }

        var paths = new char[length];
        return CM_Get_Device_Interface_List(kind, null, paths, length, 0) != 0 ? [] : new string(paths).Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    // ---- Open programs.

    public override IReadOnlyList<string> OpenPrograms()
    {
        var found = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var process in global::System.Diagnostics.Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    // Programs from the Microsoft Store are all in the window of one of Windows', which says nothing but their titles.
                    if (process.MainWindowHandle != 0 && process.MainWindowTitle.Length > 0 && process.ProcessName is not ("ApplicationFrameHost" or "TextInputHost" or "explorer" or "ShellExperienceHost" or "SystemSettings"))
                    {
                        found.Add(process.MainModule?.FileVersionInfo.FileDescription is { Length: > 0 } name ? name.Trim() : process.ProcessName);
                    }
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException or FileNotFoundException)
                {
                    // It is over by now, or an administrator's.
                }
            }
        }

        return [.. found];
    }

    // ---- Asking Windows.

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFirmwareType(out uint kind);

    [LibraryImport("tbs")]
    private static partial uint Tbsi_GetDeviceInfo(uint size, [In, Out] uint[] about);

    [LibraryImport("kernel32", EntryPoint = "K32GetPerformanceInfo")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetPerformanceInfo([In, Out] byte[] about, uint size);

    [LibraryImport("user32")]
    private static partial int GetDisplayConfigBufferSizes(uint which, out uint paths, out uint modes);

    [LibraryImport("user32")]
    private static partial int QueryDisplayConfig(uint which, ref uint paths, [Out] byte[] allPaths, ref uint modes, [Out] byte[] allModes, nint topology);

    [LibraryImport("user32")]
    private static partial int DisplayConfigGetDeviceInfo([In, Out] byte[] about);

    [LibraryImport("cfgmgr32", EntryPoint = "CM_Get_Device_ID_List_SizeW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint CM_Get_Device_ID_List_Size(out uint length, string filter, uint flags);

    [LibraryImport("cfgmgr32", EntryPoint = "CM_Get_Device_ID_ListW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint CM_Get_Device_ID_List(string filter, [Out] char[] ids, uint length, uint flags);

    [LibraryImport("hid")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool HidD_GetPreparsedData(Microsoft.Win32.SafeHandles.SafeFileHandle device, out nint about);

    [LibraryImport("hid")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool HidD_FreePreparsedData(nint about);

    [LibraryImport("hid")]
    private static partial int HidP_GetCaps(nint about, [Out] ushort[] can);

    [LibraryImport("hid")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool HidD_GetManufacturerString(Microsoft.Win32.SafeHandles.SafeFileHandle device, [Out] byte[] text, uint size);

    [LibraryImport("hid")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool HidD_GetProductString(Microsoft.Win32.SafeHandles.SafeFileHandle device, [Out] byte[] text, uint size);
}
