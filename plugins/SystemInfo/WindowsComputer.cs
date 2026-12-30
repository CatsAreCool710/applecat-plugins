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
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32;

namespace SystemInfo;

/// <summary>Asks Windows about the computer, only for what every user may know.</summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsComputer : Computer, IDisposable
{
    private readonly Nvidia _nvidia = new();
    private readonly Version _version = Environment.OSVersion.Version;
    private readonly Counters _counters = new();
    private Firmware? _table;

    public override string System => "Windows";

    public override string Release => ReleaseOf(_version, OfWindows("InstallationType"), OfWindows("ProductName"));

    internal static string ReleaseOf(Version version, string type, string product)
    {
        if (type.StartsWith("Server", StringComparison.OrdinalIgnoreCase) || product.StartsWith("Windows Server", StringComparison.OrdinalIgnoreCase))
        {
            var year = product.Split(' ').FirstOrDefault(word => word.Length == 4 && word.All(char.IsAsciiDigit));
            return year is null ? "Server" : "Server " + year;
        }

        // Windows still counts 11 as 10, with a higher last number.
        return version.Build >= 22000 ? "11" : version.Major.ToString(CultureInfo.InvariantCulture);
    }

    public override string Edition => OfWindows("EditionID") switch { "Core" => "Home", "Professional" => "Pro", var other => other };

    public override string Version => OfWindows("DisplayVersion");

    public override string Build => _version.Build.ToString(CultureInfo.InvariantCulture) + (OfWindows("UBR") is { Length: > 0 } update ? "." + update : "");

    public override string Model => Named(Bios("SystemManufacturer"), Bios("SystemProductName"));

    public override string Board => Named(Bios("BaseBoardManufacturer"), Bios("BaseBoardProduct"));

    public override string Firmware => Named(Bios("BIOSVersion"), Bios("BIOSReleaseDate"));

    public override (string Maker, string Name, string Version) BoardParts => (Bios("BaseBoardManufacturer"), Bios("BaseBoardProduct"), Bios("BaseBoardVersion"));

    public override (string Maker, string Version, string Date) FirmwareParts => (Bios("BIOSVendor"), Bios("BIOSVersion"), Bios("BIOSReleaseDate"));

    public override string Case => SystemInfo.Firmware.CaseOf(Table.Case);

    public override string SecureBoot => Machine(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled") switch { 1 => "on", 0 => "off", _ => "" };

    /// <summary>A large update of Windows counts as installing it.</summary>
    public override DateTime? Installed => long.TryParse(OfWindows("InstallDate"), CultureInfo.InvariantCulture, out var at) && at > 0 ? DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime : null;

    private static object? Machine(string key, string name) => Registry.GetValue(@"HKEY_LOCAL_MACHINE\" + key, name, null);

    private static string OfWindows(string name) => Convert.ToString(Machine(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", name), CultureInfo.InvariantCulture) ?? "";

    private static string Bios(string name) => (Machine(@"HARDWARE\DESCRIPTION\System\BIOS", name) as string)?.Trim() ?? "";

    // ---- The processor and the memory.

    private const string FirstProcessor = @"HARDWARE\DESCRIPTION\System\CentralProcessor\0";

    public override string Processor => (Machine(FirstProcessor, "ProcessorNameString") as string)?.Trim() ?? "";

    public override double Speed => (Machine(FirstProcessor, "~MHz") as int? ?? 0) / 1000.0;

    /// <summary>As the Task Manager has it: how far above or below its usual speed it works.</summary>
    public override double SpeedNow() => Speed * (_counters.Read().Speed ?? 0) / 100;

    public override int Cores => Table.Cores;

    public override string Socket => Table.Socket;

    public override int Bus => Table.Bus;

    public override (long First, long Second, long Third) Caches
    {
        get
        {
            const int OfCache = 2;
            var length = 0;
            _ = GetLogicalProcessorInformationEx(OfCache, null, ref length);
            var all = new byte[length];
            if (!GetLogicalProcessorInformationEx(OfCache, all, ref length))
            {
                return default;
            }

            // Each cache is there once, however many cores share it.
            var sizes = new long[256];
            for (var at = 0; at + 16 <= length && BitConverter.ToInt32(all, at + 4) is > 0 and var size; at += size)
            {
                sizes[all[at + 8]] += BitConverter.ToUInt32(all, at + 12);
            }

            return (sizes[1], sizes[2], sizes[3]);
        }
    }

    // The time of the system has the idle time in it.
    public override (long Busy, long All)? Work() => GetSystemTimes(out var idle, out var system, out var user) ? (system + user - idle, system + user) : null;

    public override (long Total, long Free) Memory() => Status() is { } status ? ((long)status.Total, (long)status.Free) : default;

    public override (long Total, long Used) Swap()
    {
        var total = Status() is { } status ? (long)(status.TotalPaged - status.Total) : 0;
        return (total, (long)(total * (_counters.Read().PageFile ?? 0) / 100));
    }

    private static MemoryStatus? Status()
    {
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref status) ? status : null;
    }

    public override string MemoryKind => Table.MemoryKind;

    public override (int Used, int Slots) MemoryModules => (Table.Modules, Table.Slots);

    public override string MemoryMaker => Table.MemoryMaker;

    public override long MemoryMost => Table.MemoryMost;

    private Firmware Table => _table ??= ReadTable();

    private static Firmware ReadTable()
    {
        const uint Smbios = 0x52534D42;
        var table = new byte[GetSystemFirmwareTable(Smbios, 0, null, 0)];

        // Eight bytes about it come first.
        return table.Length > 8 && GetSystemFirmwareTable(Smbios, 0, table, (uint)table.Length) == table.Length ? SystemInfo.Firmware.Read(table.AsSpan(8)) : SystemInfo.Firmware.Nothing;
    }

    // ---- Graphics and screens.

    public override IReadOnlyList<string> Graphics
    {
        get
        {
            // Each output is listed, so one card comes several times. A second card that no screen
            // uses is one of this computer's too, but one that is only a program isn't.
            return [.. Devices(null, isAll: true).Where(d => d.Id.StartsWith("PCI", StringComparison.OrdinalIgnoreCase)).OrderByDescending(d => d.State & (IsAttached | IsMain)).Select(d => d.Name).Distinct()];
        }
    }

    public override long GraphicsMemory => Adapter("HardwareInformation.qwMemorySize") as long? ?? 0;

    public override string GraphicsDriver => Adapter("DriverVersion") as string ?? "";

    public override long GraphicsMemoryUsed() => (long)(_counters.Read().GraphicsMemory ?? 0);

    public override int? GraphicsLoad() => _counters.Read().Graphics is { } load ? (int)Math.Clamp(load, 0, 100) : null;

    public override double? GraphicsTemperature() => _nvidia.Temperature;

    public override double? GraphicsPower() => _nvidia.Power;

    public override string GraphicsFan() => _nvidia.Fan is { } fan ? $"{fan}%" : "";

    public override double GraphicsSpeed() => _nvidia.Speed ?? 0;

    public void Dispose() => _nvidia.Dispose();

    /// <summary>What Windows keeps of the first graphics adapter that has memory of its own.</summary>
    private static object? Adapter(string name)
    {
        using var all = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
        foreach (var number in all?.GetSubKeyNames().Where(n => n.All(char.IsAsciiDigit)) ?? [])
        {
            using var adapter = all!.OpenSubKey(number);
            if (adapter?.GetValue("HardwareInformation.qwMemorySize") is not null && adapter.GetValue(name) is { } value)
            {
                return value;
            }
        }

        return null;
    }

    private static List<DisplayDevice> Devices(string? output, uint flags = 0, bool isAll = false)
    {
        var found = new List<DisplayDevice>();
        for (var i = 0u; ; i++)
        {
            var device = new DisplayDevice { Size = (uint)Marshal.SizeOf<DisplayDevice>() };
            if (!EnumDisplayDevices(output, i, ref device, flags))
            {
                return found;
            }

            if (isAll || (device.State & IsAttached) != 0)
            {
                found.Add(device);
            }
        }
    }

    /// <summary>What screens are on, the main one first.</summary>
    private static IEnumerable<DisplayDevice> Outputs() => Devices(null).OrderByDescending(d => d.State & IsMain);

    public override IReadOnlyList<string> Screens()
    {
        var found = new List<string>();
        foreach (var output in Outputs())
        {
            var mode = new DisplayMode { Size = (ushort)Marshal.SizeOf<DisplayMode>() };
            if (EnumDisplaySettings(output.Output, CurrentMode, ref mode))
            {
                found.Add($"{mode.Width}x{mode.Height}{(mode.Rate > 1 ? $" at {mode.Rate} Hz" : "")}");
            }
        }

        return found;
    }

    public override IReadOnlyList<string> Monitors()
    {
        const uint AsPath = 1;
        var found = new List<string>();
        foreach (var screen in Outputs().SelectMany(o => Devices(o.Output, AsPath)))
        {
            // Such as \\?\DISPLAY#DEL41D9#5&2ab1&0&UID4357#{...}, which has its place in the registry in it.
            if (screen.Id.Split('#') is [_, var kind, var one, ..]
                && Machine($@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{kind}\{one}\Device Parameters", "EDID") is byte[] about && ScreenFacts.Read(about)?.ToString() is { Length: > 0 } name)
            {
                found.Add(name);
            }
        }

        return found;
    }

    public override string Scale() => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 14393) ? $"{GetDpiForSystem() * 100 / 96}%" : "";

    public override string Theme() => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", null) is 0 ? "dark" : "light";

    public override string Contrast() =>
        int.TryParse(Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Accessibility\HighContrast", "Flags", null) as string, CultureInfo.InvariantCulture, out var flags) && (flags & 1) != 0 ? "on" : "";

    // ---- Sound. First which one the user chose, and then its name.

    private const uint GetPreferred = 0x2015;

    public override string Audio()
    {
        var output = new WaveDevice();
        return waveOutMessage(-1, GetPreferred, out var number, out _) == 0 && number >= 0
            && waveOutGetDevCaps(number, ref output, (uint)Marshal.SizeOf<WaveDevice>()) == 0 ? Whole(output.Name, "Render") : "";
    }

    public override string Microphone()
    {
        // The same without its last field, which is only for what sound comes out of.
        var input = new WaveDevice();
        return waveInMessage(-1, GetPreferred, out var number, out _) == 0 && number >= 0
            && waveInGetDevCaps(number, ref input, (uint)Marshal.SizeOf<WaveDevice>() - 4) == 0 ? Whole(input.Name, "Capture") : "";
    }

    /// <summary>That way a name has 31 letters at most, so the whole of it is looked for where Windows keeps them.</summary>
    private static string Whole(string name, string kind)
    {
        if (name.Length < 31)
        {
            return name.Trim();
        }

        using var all = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\" + kind);
        foreach (var id in all?.GetSubKeyNames() ?? [])
        {
            using var about = all!.OpenSubKey(id + @"\Properties");
            var whole = $"{about?.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2")} ({about?.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6")})";
            if (whole.StartsWith(name, StringComparison.Ordinal))
            {
                return whole;
            }
        }

        return name.Trim();
    }

    // ---- Drives.

    public override IReadOnlyList<string> Places()
    {
        // Not those elsewhere on the network, which can take long to answer, nor what a program shows as a drive.
        var system = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
        return [system, .. DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.Name != system && IsThing(d.Name)).Select(d => d.Name)];
    }

    /// <summary>Whether a place is on a disk. A program that only shows one says that it is something else.</summary>
    private static bool IsThing(string place)
    {
        const uint GetNumber = 0x2D1080;
        const uint GetExtents = 0x560000;
        const int IsDisk = 7;
        using var disk = Open(place);
        var number = new byte[12];

        // One that is spread over several disks has no number, but knows where it is.
        return !disk.IsInvalid && (Ask(disk, GetNumber, [], number) ? BitConverter.ToInt32(number) == IsDisk : Ask(disk, GetExtents, [], new byte[1024]));
    }

    public override bool IsWithinAnother(string place)
    {
        using var disk = Open(place);
        var about = new byte[1024];
        return !disk.IsInvalid && Ask(disk, QueryStorage, new byte[12], about) && IsFile(about);
    }

    private static Microsoft.Win32.SafeHandles.SafeFileHandle Open(string place) => CreateFile($@"\\.\{place[..2]}", 0, FileShare.ReadWrite, 0, FileMode.Open, 0, 0);

    /// <summary>Whether a drive says about itself that it is a file.</summary>
    private static bool IsFile(byte[] about) => BitConverter.ToInt32(about, 28) is 14 or 15;

    public override IReadOnlyList<Disk> Disks()
    {
        var found = new List<Disk>();
        for (var i = 0; i < 32; i++)
        {
            // Without asking to read it, every user may ask what it is.
            using var disk = CreateFile($@"\\.\PhysicalDrive{i}", 0, FileShare.ReadWrite, 0, FileMode.Open, 0, 0);
            var about = new byte[1024];
            var size = new byte[256];
            if (disk.IsInvalid || !Ask(disk, QueryStorage, new byte[12], about) || !Ask(disk, GetGeometry, [], size))
            {
                continue;
            }

            var isSpinning = new byte[12];
            var isKnown = Ask(disk, QueryStorage, [7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], isSpinning);
            var kind = BitConverter.ToInt32(about, 28) switch
            {
                17 => "NVMe SSD",
                12 or 13 => "memory card",
                7 => "USB drive",
                _ when IsFile(about) => null,
                _ => isKnown && isSpinning[8] != 0 ? "hard drive" : "SSD",
            };
            if (kind is not null)
            {
                found.Add(new(NameIn(about), BitConverter.ToInt64(size, 24), kind));
            }
        }

        return found;
    }

    public override IReadOnlyList<string> OpticalDrives()
    {
        var found = new List<string>();
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.CDRom))
        {
            using var disk = Open(drive.Name);
            var about = new byte[1024];
            if (!disk.IsInvalid && Ask(disk, QueryStorage, new byte[12], about) && NameIn(about) is { Length: > 0 } name)
            {
                found.Add(name);
            }
        }

        return found;
    }

    /// <summary>The maker and model in what a drive says about itself.</summary>
    private static string NameIn(byte[] about)
    {
        string Text(int at) => BitConverter.ToInt32(about, at) is > 0 and < 1023 and var from ? Encoding.ASCII.GetString(about.AsSpan(from)).Split('\0')[0].Trim() : "";
        return Named(Text(12) is "NVMe" or "ATA" ? "" : Text(12), Text(16));
    }

    private const uint QueryStorage = 0x2D1400;
    private const uint GetGeometry = 0x700A0;

    private static bool Ask(Microsoft.Win32.SafeHandles.SafeFileHandle device, uint what, byte[] about, byte[] answer) =>
        DeviceIoControl(device, what, about, (uint)about.Length, answer, (uint)answer.Length, out _, 0);

    // ---- Power.

    public override Battery? Battery()
    {
        // 128 is for no battery, and 255 for a computer that can't tell.
        if (!GetSystemPowerStatus(out var power) || (power.Battery & 128) != 0 || power.Percent > 100)
        {
            return null;
        }

        var (health, cycles, watts, holds) = Wear();
        return new(power.Percent, (power.Battery & 8) != 0, power.IsPluggedIn == 1)
        {
            Left = power.SecondsLeft > 0 ? TimeSpan.FromSeconds(power.SecondsLeft) : null,
            Health = health,
            Cycles = cycles,
            Power = watts,
            Holds = holds,
        };
    }

    /// <summary>What the battery itself knows of how it has aged, and what it does now.</summary>
    private static (int? Health, int? Cycles, double? Power, double? Holds) Wear()
    {
        const uint QueryTag = 0x294040;
        const uint QueryInformation = 0x294044;
        const uint QueryStatus = 0x29404C;
        const uint OnlyParts = 0x40000000;
        foreach (var path in Interfaces(new("72631e54-78a4-11d0-bcf7-00aa00b7b32a")))
        {
            const uint ReadAndWrite = 0xC0000000;
            using var battery = CreateFile(path, ReadAndWrite, FileShare.ReadWrite, 0, FileMode.Open, 0, 0);
            var tag = new byte[4];
            var about = new byte[36];
            if (!battery.IsInvalid && Ask(battery, QueryTag, new byte[4], tag) && Ask(battery, QueryInformation, [.. tag, 0, 0, 0, 0, 0, 0, 0, 0], about))
            {
                var (made, full, cycles) = (BitConverter.ToUInt32(about, 12), BitConverter.ToUInt32(about, 16), BitConverter.ToUInt32(about, 32));

                // Some count in parts of what they hold, which is no energy.
                var state = new byte[16];
                var isEnergy = (BitConverter.ToUInt32(about, 0) & OnlyParts) == 0;
                double? watts = isEnergy && Ask(battery, QueryStatus, [.. tag, .. new byte[16]], state) && BitConverter.ToInt32(state, 12) is not (0 or int.MinValue) and var rate ? Math.Abs(rate / 1000.0) : null;
                return (made is > 0 and < uint.MaxValue && full is > 0 and < uint.MaxValue ? (int)Math.Min(100, full * 100L / made) : null, cycles is > 0 and < 100_000 ? (int)cycles : null,
                    watts, isEnergy && full is > 0 and < uint.MaxValue ? full / 1000.0 : null);
            }
        }

        return default;
    }

    public override string PowerPlan()
    {
        if (PowerGetActiveScheme(0, out var plan) != 0)
        {
            return "";
        }

        try
        {
            var name = new byte[512];
            var length = (uint)name.Length;
            return PowerReadFriendlyName(0, plan, 0, 0, name, ref length) == 0 ? Encoding.Unicode.GetString(name, 0, (int)length).TrimEnd('\0') : "";
        }
        finally
        {
            Marshal.FreeHGlobal(plan);
        }
    }

    // ---- Asking Windows.

    private const uint IsAttached = 1;
    private const uint IsMain = 4;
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
    private struct WaveDevice
    {
        public ushort Maker;
        public ushort Product;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Name;
        public uint Formats;
        public ushort Channels;
        public ushort Reserved;
        public uint Support;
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
    private static partial bool GetSystemTimes(out long idle, out long system, out long user);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetLogicalProcessorInformationEx(int about, [Out] byte[]? answer, ref int length);

    [LibraryImport("user32")]
    private static partial uint GetDpiForSystem();

    [LibraryImport("winmm")]
    private static partial uint waveOutMessage(nint device, uint message, out int number, out uint flags);

    [LibraryImport("winmm")]
    private static partial uint waveInMessage(nint device, uint message, out int number, out uint flags);

    [LibraryImport("kernel32")]
    private static partial uint GetSystemFirmwareTable(uint provider, uint id, [Out] byte[]? table, uint size);

    [LibraryImport("kernel32", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, FileShare share, nint security, FileMode mode, uint flags, nint like);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle device, uint what, byte[] about, uint aboutSize, [Out] byte[] answer, uint answerSize, out uint size, nint overlapped);

    [LibraryImport("cfgmgr32", EntryPoint = "CM_Get_Device_Interface_List_SizeW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint CM_Get_Device_Interface_List_Size(out uint length, in Guid kind, string? device, uint flags);

    [LibraryImport("cfgmgr32", EntryPoint = "CM_Get_Device_Interface_ListW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint CM_Get_Device_Interface_List(in Guid kind, string? device, [Out] char[] paths, uint length, uint flags);

    [LibraryImport("powrprof")]
    private static partial uint PowerGetActiveScheme(nint root, out nint plan);

    [LibraryImport("powrprof")]
    private static partial uint PowerReadFriendlyName(nint root, nint plan, nint group, nint setting, [Out] byte[] name, ref uint length);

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

    [DllImport("winmm", CharSet = CharSet.Unicode, EntryPoint = "waveOutGetDevCapsW")]
    private static extern uint waveOutGetDevCaps(nint device, ref WaveDevice output, uint size);

    [DllImport("winmm", CharSet = CharSet.Unicode, EntryPoint = "waveInGetDevCapsW")]
    private static extern uint waveInGetDevCaps(nint device, ref WaveDevice input, uint size);
#pragma warning restore SYSLIB1054
}
