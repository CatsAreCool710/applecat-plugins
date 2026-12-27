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
using System.Runtime.InteropServices;
using AppleCat.Core.Extensions;
using Microsoft.Win32;

namespace SystemInfo;

/// <summary>Tells about the computer, when the user asks for it.</summary>
public sealed partial class SystemInfoPlugin : IPlugin
{
    private const string Usual = "$sysname $sysrelease ($sysbuild, $sysarch)[, $cpu], $cores threads[, $gpu][, $memory memory][, $storage][, up $uptime]";
    private Func<string> _sizes = static () => "GB";
    private Func<string> _decimals = static () => "0";
    private Func<string> _times = static () => "short";
    private Func<string> _drives = static () => "system";

    public void Start(Extension applecat)
    {
        ArgumentNullException.ThrowIfNull(applecat);
        applecat.Title = "System info";
        var format = applecat.AddSetting(new ExtensionSetting("format", "What /sysinfo says", Usual)
        {
            WhyNot = static text => string.IsNullOrWhiteSpace(text) ? "type something, such as $cpu, $memory memory" : null,
        });
        _sizes = applecat.AddSetting(new ExtensionSetting("sizes", "Sizes", "GB")
        {
            Kind = ExtensionSettingKind.Choice,
            Choices = ["GB", "GB1000", "GiB"],
            ChoiceLabels = ["GB, counted in 1024s as Windows does", "GB, counted in 1000s as on the box", "GiB"],
        });
        _decimals = applecat.AddSetting(new ExtensionSetting("decimals", "Decimal places of sizes", "0") { Kind = ExtensionSettingKind.Number, Most = 2 });
        _times = applecat.AddSetting(new ExtensionSetting("uptime", "Time since restart", "short")
        {
            Kind = ExtensionSettingKind.Choice,
            Choices = ["short", "long", "words"],
            ChoiceLabels = ["Short, such as 2d 3h", "With minutes and seconds, such as 2d 3h 4m 5s", "In words, such as 2 days and 3 hours"],
        });
        _drives = applecat.AddSetting(new ExtensionSetting("drives", "Storage", "system")
        {
            Kind = ExtensionSettingKind.Choice,
            Choices = ["system", "all"],
            ChoiceLabels = ["The system drive", "All drives in this computer"],
        });

        // These never change while the computer is on.
        var version = Environment.OSVersion.Version;
        var processor = Processor();
        var board = $"{Bios("BaseBoardManufacturer")} {Bios("BaseBoardProduct")}".Trim();
        applecat.AddVariable("sysname", "the system, such as Windows", () => OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "macOS" : "Linux");

        // Windows still counts 11 as 10, with a higher last number.
        applecat.AddVariable("sysrelease", "its version, such as 11", () =>
            OperatingSystem.IsWindows() ? version.Build >= 22000 ? "11" : version.Major.ToString(CultureInfo.InvariantCulture) : version.ToString());
        applecat.AddVariable("sysbuild", "its build, such as 26100", () => version.Build.ToString(CultureInfo.InvariantCulture));
        applecat.AddVariable("sysarch", "the kind of processor, such as X64", () => RuntimeInformation.OSArchitecture.ToString());
        applecat.AddVariable("cpu", "the computer's processor", () => processor);
        applecat.AddVariable("cores", "how many threads the processor runs at once", () => Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture));
        applecat.AddVariable("gpu", "its graphics", () => string.Join(" and ", Graphics()));
        applecat.AddVariable("board", "its main board", () => board);
        applecat.AddVariable("memory", "how much memory it has", () => Size(Memory().Total));
        applecat.AddVariable("memoryused", "how much of its memory is in use", () => Memory() is var (total, free) && total > 0 ? Size(total - free) : "");
        applecat.AddVariable("memoryfree", "how much of its memory is free", () => Size(Memory().Free));
        applecat.AddVariable("storage", "free and total space on its drives", Storage);
        applecat.AddVariable("screen", "its main screen, such as 1920x1080 at 60 Hz", Screen);
        applecat.AddVariable("battery", "its battery, such as 80%, charging", Battery);
        applecat.AddVariable("uptime", "how long the computer has been on", () => Length(TimeSpan.FromMilliseconds(Environment.TickCount64), _times()));
        applecat.AddCommand("sysinfo", "[-me]", "Tells this conversation about your computer. With -me, only you hear it", c => c.TellAsync(format()));
    }

    // ---- How it is written.

    private string Size(long bytes) => Size(bytes, _sizes(), int.Parse(_decimals(), CultureInfo.InvariantCulture));

    internal static string Size(long bytes, string sizes, int decimals) => bytes <= 0 ? ""
        : (bytes / (sizes == "GB1000" ? 1e9 : 1 << 30)).ToString("F" + decimals, CultureInfo.InvariantCulture) + (sizes == "GiB" ? " GiB" : " GB");

    internal static string Length(TimeSpan time, string style)
    {
        (int Count, string Letter, string Word)[] parts = [(time.Days, "d", "day"), (time.Hours, "h", "hour"), (time.Minutes, "m", "minute"), (time.Seconds, "s", "second")];

        // Without days or hours that would be 0, and all but the longest two unless it is to be exact.
        var from = Math.Min(Array.FindIndex(parts, p => p.Count > 0) is >= 0 and var first ? first : 3, style == "long" ? 3 : 2);
        var shown = style == "long" ? parts[from..] : parts[from..Math.Min(from + 2, 3)];
        return style == "words"
            ? string.Join(" and ", shown.Where(p => p.Count > 0 || shown.All(s => s.Count == 0)).Select(p => $"{p.Count} {p.Word}{(p.Count == 1 ? "" : "s")}"))
            : string.Join(' ', shown.Select(p => p.Count + p.Letter));
    }

    // ---- What there is.

    private static string Processor() => OperatingSystem.IsWindows()
        ? (Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string)?.Trim() ?? ""
        : AfterColon("/proc/cpuinfo", "model name");

    private static string Bios(string name) =>
        OperatingSystem.IsWindows() ? (Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS", name, null) as string)?.Trim() ?? "" : "";

    /// <summary>What Linux tells in a file of names and values.</summary>
    private static string AfterColon(string file, string name)
    {
        try
        {
            return OperatingSystem.IsLinux() && File.ReadLines(file).FirstOrDefault(l => l.StartsWith(name, StringComparison.Ordinal)) is { } line
                ? line[(line.IndexOf(':', StringComparison.Ordinal) + 1)..].Trim() : "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    private static (long Total, long Free) Memory()
    {
        if (OperatingSystem.IsWindows())
        {
            var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
            return GlobalMemoryStatusEx(ref status) ? ((long)status.Total, (long)status.Free) : (0, 0);
        }

        static long Bytes(string name) => long.TryParse(AfterColon("/proc/meminfo", name).Split(' ')[0], CultureInfo.InvariantCulture, out var kilobytes) ? kilobytes * 1024 : 0;
        return OperatingSystem.IsLinux() ? (Bytes("MemTotal"), Bytes("MemAvailable")) : (GC.GetGCMemoryInfo().TotalAvailableMemoryBytes, 0);
    }

    private string Storage()
    {
        // Not those elsewhere on the network, which can take long to answer.
        var system = Path.GetPathRoot(Environment.SystemDirectory) is { Length: > 0 } root ? root : "/";
        if (_drives() != "all")
        {
            return Space(new DriveInfo(system));
        }

        var drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed).Select(d => (d.Name, Space: Space(d))).Where(d => d.Space.Length > 0);
        return string.Join(", ", drives.Select(d => $"{d.Name.TrimEnd('\\')} {d.Space}"));
    }

    private string Space(DriveInfo drive)
    {
        try
        {
            return $"{Size(drive.AvailableFreeSpace)} free of {Size(drive.TotalSize)}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // It is locked, or there is nothing in it.
            return "";
        }
    }

    private static List<string> Graphics()
    {
        var found = new List<string>();
        for (var i = 0u; OperatingSystem.IsWindows(); i++)
        {
            var device = new DisplayDevice { Size = (uint)Marshal.SizeOf<DisplayDevice>() };
            if (!EnumDisplayDevices(null, i, ref device, 0))
            {
                break;
            }

            // Each output is listed, so one card comes several times.
            if ((device.State & IsAttached) != 0 && !found.Contains(device.Name))
            {
                found.Add(device.Name);
            }
        }

        return found;
    }

    private static string Screen()
    {
        if (!OperatingSystem.IsWindows())
        {
            return "";
        }

        var mode = new DisplayMode { Size = (ushort)Marshal.SizeOf<DisplayMode>() };
        return EnumDisplaySettings(null, CurrentMode, ref mode) ? $"{mode.Width}x{mode.Height}{(mode.Rate > 1 ? $" at {mode.Rate} Hz" : "")}" : "";
    }

    private static string Battery()
    {
        // 128 is for no battery, and 255 for a computer that can't tell.
        return OperatingSystem.IsWindows() && GetSystemPowerStatus(out var power) && (power.Battery & 128) == 0 && power.Percent <= 100
            ? $"{power.Percent}%{((power.Battery & 8) != 0 ? ", charging" : power.IsPluggedIn == 1 ? ", plugged in" : "")}" : "";
    }

    // ---- Asking Windows.

    private const uint IsAttached = 1;
    private const int CurrentMode = -1;

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length;
        public uint Load;
        public ulong Total;
        public ulong Free;
        public ulong TotalPaged;
        public ulong FreePaged;
        public ulong TotalVirtual;
        public ulong FreeVirtual;
        public ulong Extended;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte IsPluggedIn;
        public byte Battery;
        public byte Percent;
        public byte Saver;
        public int SecondsLeft;
        public int SecondsWhenFull;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public uint Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Output;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Name;
        public uint State;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Key;
    }

    /// <summary>DEVMODEW, of which only the screen's part matters here.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Name;
        public ushort Version;
        public ushort DriverVersion;
        public ushort Size;
        public ushort Extra;
        public uint Fields;
        public int X;
        public int Y;
        public uint Orientation;
        public uint FixedOutput;
        public short Color;
        public short Duplex;
        public short VerticalResolution;
        public short TrueType;
        public short Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Form;
        public ushort PixelsPerInch;
        public uint BitsPerPixel;
        public uint Width;
        public uint Height;
        public uint Flags;
        public uint Rate;
        public uint ColorMethod;
        public uint ColorIntent;
        public uint Media;
        public uint Dither;
        public uint Reserved1;
        public uint Reserved2;
        public uint PanningWidth;
        public uint PanningHeight;
    }

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemPowerStatus(out PowerStatus status);

#pragma warning disable SYSLIB1054 // Texts of a fixed length inside these are what LibraryImport can't do.
    [DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplayDevicesW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayDevices(string? output, uint number, ref DisplayDevice device, uint flags);

    [DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplaySettingsW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplaySettings(string? output, int number, ref DisplayMode mode);
#pragma warning restore SYSLIB1054
}
