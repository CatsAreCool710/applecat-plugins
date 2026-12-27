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
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using AppleCat.Core;
using AppleCat.Core.Extensions;
using Microsoft.Win32;

namespace SystemInfo;

/// <summary>Tells about the computer, when the user asks for it.</summary>
public sealed partial class SystemInfoPlugin : IPlugin
{
    private const string Usual = "$sysname $sysrelease[ $sysedition][ $sysversion] ($sysbuild, $sysarch)[, $cpu], $cores threads[, $gpu][, $memory memory][, $storage][, up $uptime]";
    private const string Everything = "$sysname $sysrelease[ $sysedition][ $sysversion] ($sysbuild, $sysarch)[, computer $model][, main board $board][, firmware $bios]"
        + "[, $cpu], $cores threads[, $cpuspeed][, $cpuload busy][, $gpu][, $gpumemory graphics memory][, graphics driver $gpudriver]"
        + "[, $memory memory][, $memoryused in use][, $memoryload][, $memoryfree free][, storage $storage][, screens $screens][, scale $scale][, $theme theme][, sound $audio]"
        + "[, battery $battery][, $batterytime left][, up $uptime][, on since $started][, $processes processes][, .NET $dotnet][, AppleCat uses $appmemory]";
    private Func<string> _sizes = static () => "GB";
    private Func<string> _units = static () => "auto";
    private Func<string> _decimals = static () => "0";
    private Func<string> _times = static () => "short";
    private Func<string> _drives = static () => "system";

    public void Start(Extension applecat)
    {
        ArgumentNullException.ThrowIfNull(applecat);
        applecat.Title = "System info";
        var format = applecat.AddSetting(new ExtensionSetting("format", "What /sysinfo says", Usual)
        {
            HasVariables = true,
            Presets =
            [
                ("Usual", Usual),
                ("Short", "[$cpu][, $memory memory][, $gpu]"),
                ("Memory and storage", "[$memoryused of $memory memory in use][, storage $storage]"),
                ("Everything", Everything),
                ("Everything, with what says something about you, such as your screen reader and private address", Everything
                    + "[, screen reader $screenreader][, contrast theme $contrast][, online by $connection][, traffic $traffic][, computer name $computername][, private address $privateaddress]"),
                ("Only Windows and the time since restart", "[$sysname $sysrelease][, up $uptime]"),
            ],
            WhyNot = static text => string.IsNullOrWhiteSpace(text) ? "type something, such as $cpu, $memory memory" : null,
        });
        _sizes = applecat.AddSetting(new ExtensionSetting("sizes", "Sizes", "GB")
        {
            Kind = ExtensionSettingKind.Choice,
            Choices = ["GB", "GB1000", "GiB"],
            ChoiceLabels = ["GB and TB, counted in 1024s as Windows does", "GB and TB, counted in 1000s as on the box", "GiB and TiB"],
        });
        _units = applecat.AddSetting(new ExtensionSetting("units", "Units", "auto")
        {
            Kind = ExtensionSettingKind.Choice,
            Choices = ["auto", "G", "T"],
            ChoiceLabels = ["Automatic, such as 512 MB, 32 GB or 1.8 TB", "Always GB", "Always TB"],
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

        foreach (var part in Parts())
        {
            applecat.AddVariable(part.Name, part.About, part.Read);
            _parts.Add(part);
        }

        applecat.AddCommand(
            "sysinfo", "[PART…, list or settings] [-me]",
            "Tells this conversation about your computer, or only one part, such as cpu. list shows you every part. With -me, only you hear it",
            c => RunAsync(c, applecat, format),
            (_, words) => _parts.Select(p => p.Name).Concat(words.Count == 1 ? ["list", "settings", "-me"] : ["-me"]));
    }

    private Task<bool> RunAsync(CommandCall c, Extension applecat, Func<string> format)
    {
        var words = c.Rest.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !w.Equals("-me", StringComparison.OrdinalIgnoreCase)).Select(w => w.TrimStart('$')).ToList();
        if (words is [var only] && only.Equals("settings", StringComparison.OrdinalIgnoreCase))
        {
            applecat.OpenSettings();
            return Task.FromResult(true);
        }

        if (words is [var all] && all.Equals("list", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var part in _parts)
            {
                c.Show($"{part.Name}, {part.Title}: {(Try(part) is { Length: > 0 } value ? value : "unknown")}{(part.IsPrivate ? " (says something about you)" : "")}");
            }

            c.App.Announcer.Answer($"{_parts.Count} parts listed");
            return Task.FromResult(true);
        }

        if (words.Count == 0)
        {
            return c.TellAsync(format());
        }

        var told = new List<string>();
        foreach (var word in words)
        {
            if (_parts.Find(p => p.Name.Equals(word, StringComparison.OrdinalIgnoreCase)) is not { } part)
            {
                c.App.Announcer.Answer($"There is no part {word}. /sysinfo list has them all");
                return Task.FromResult(false);
            }

            if (Try(part) is { Length: > 0 } value)
            {
                told.Add($"{part.Title}: {value}");
            }
        }

        if (told.Count == 0)
        {
            c.App.Announcer.Answer("This computer doesn't tell that");
            return Task.FromResult(false);
        }

        // A $ in it is only text.
        return c.TellAsync(string.Join(", ", told).Replace("$", "$$", StringComparison.Ordinal));
    }

    private static string Try(Part part)
    {
        try
        {
            return part.Read();
        }
#pragma warning disable CA1031 // One part that this computer can't tell is no reason not to tell the others.
        catch (Exception)
#pragma warning restore CA1031
        {
            return "";
        }
    }

    /// <summary>Something to tell. What is private says something about the user and not only about the computer.</summary>
    private sealed record Part(string Name, string Title, string About, Func<string> Read, bool IsPrivate = false);

    private readonly List<Part> _parts = [];

    private List<Part> Parts()
    {
        // These never change while the computer is on.
        var version = Environment.OSVersion.Version;
        var processor = Processor();
        var board = Named("BaseBoardManufacturer", "BaseBoardProduct");
        var model = Named("SystemManufacturer", "SystemProductName");
        var graphics = new Lazy<string>(() => string.Join(" and ", Graphics()));
        static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);
        return
        [
            new("sysname", "System", "the system, such as Windows", () => OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "macOS" : "Linux"),

            // Windows still counts 11 as 10, with a higher last number.
            new("sysrelease", "Release", "its version, such as 11", () => OperatingSystem.IsWindows() ? version.Build >= 22000 ? "11" : Number(version.Major) : version.ToString()),
            new("sysedition", "Edition", "its edition, such as Pro", () => OfWindows("EditionID") switch { "Core" => "Home", "Professional" => "Pro", var other => other }),
            new("sysversion", "Version", "its yearly version, such as 25H2", () => OfWindows("DisplayVersion")),
            new("sysbuild", "Build", "its build, such as 26100.2314", () => OfWindows("UBR") is { Length: > 0 } update ? $"{version.Build}.{update}" : Number(version.Build)),
            new("sysarch", "Processor type", "the kind of processor, such as X64", () => RuntimeInformation.OSArchitecture.ToString()),
            new("model", "Computer", "the maker and model of the computer", () => model),
            new("board", "Main board", "its main board", () => board),
            new("bios", "Firmware", "the version and date of its firmware", () => Named("BIOSVersion", "BIOSReleaseDate")),
            new("cpu", "Processor", "the computer's processor", () => processor),
            new("cores", "Threads", "how many threads the processor runs at once", () => Number(Environment.ProcessorCount)),
            new("cpuspeed", "Processor speed", "its usual speed, such as 3.8 GHz", Speed),
            new("cpuload", "Processor in use", "how busy the processor is now, such as 12%", Load),
            new("gpu", "Graphics", "its graphics", () => graphics.Value),
            new("gpumemory", "Graphics memory", "how much memory the graphics have", () => Size(Adapter("HardwareInformation.qwMemorySize") as long? ?? 0)),
            new("gpudriver", "Graphics driver", "the version of the graphics driver", () => Adapter("DriverVersion") as string ?? ""),
            new("memory", "Memory", "how much memory it has", () => Size(Memory().Total)),
            new("memoryused", "Memory in use", "how much of its memory is in use", () => Memory() is var (total, free) && total > 0 ? Size(total - free) : ""),
            new("memoryfree", "Free memory", "how much of its memory is free", () => Size(Memory().Free)),
            new("memoryload", "Memory in use", "how much of its memory is in use, such as 45%", () => Memory() is var (total, free) && total > 0 ? $"{(total - free) * 100 / total}%" : ""),
            new("storage", "Storage", "free and total space on its drives", Storage),
            new("screen", "Screen", "its main screen, such as 1920x1080 at 60 Hz", () => Screens().FirstOrDefault() ?? ""),
            new("screens", "Screens", "all its screens", () => string.Join(", ", Screens())),
            new("scale", "Scale", "how large Windows shows things, such as 150%", () => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 14393) ? $"{GetDpiForSystem() * 100 / 96}%" : ""),
            new("theme", "Theme", "dark or light", Theme),
            new("audio", "Sound", "what sound comes out of", Audio),
            new("battery", "Battery", "its battery, such as 80%, charging", Battery),
            new("batterytime", "Battery time left", "how long the battery will last, such as 2h 5m", () => Power() is { SecondsLeft: > 0 } power ? Length(TimeSpan.FromSeconds(power.SecondsLeft), _times()) : ""),
            new("uptime", "Up", "how long the computer has been on", () => Length(TimeSpan.FromMilliseconds(Environment.TickCount64), _times())),
            new("started", "On since", "when the computer was started", () => DateTime.Now.AddMilliseconds(-Environment.TickCount64).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
            new("processes", "Processes", "how many programs and services are running", () => Number(System.Diagnostics.Process.GetProcesses().Length)),
            new("dotnet", ".NET", "the version of .NET that AppleCat runs on", () => Environment.Version.ToString()),
            new("appmemory", "AppleCat's memory", "how much memory AppleCat uses", () => $"{Environment.WorkingSet >> 20} MB"),
            new("screenreader", "Screen reader", "the screen reader that is running, such as NVDA", ScreenReader, IsPrivate: true),
            new("contrast", "Contrast theme", "on, when Windows has a contrast theme", Contrast, IsPrivate: true),
            new("connection", "Connection", "how it is online, such as Wi-Fi, 866 Mbps", Connection, IsPrivate: true),
            new("traffic", "Traffic", "what was received and sent since the computer was started", Traffic, IsPrivate: true),
            new("computername", "Computer name", "the name that the computer was given", () => Environment.MachineName, IsPrivate: true),
            new("privateaddress", "Private address", "its address in your own network", () => string.Join(", ", Addresses()), IsPrivate: true),
        ];
    }

    // ---- How it is written.

    private string Size(long bytes) => Size(bytes, int.Parse(_decimals(), CultureInfo.InvariantCulture));

    private string Size(long bytes, int decimals) => Size(bytes, _sizes(), decimals, _units());

    internal static string Size(long bytes, string sizes, int decimals, string units = "auto")
    {
        if (bytes <= 0)
        {
            return "";
        }

        var step = sizes == "GB1000" ? 1000.0 : 1024;
        var whole = Math.Pow(step, 3);
        var unit = units is "G" or "T" ? units[0] : bytes >= whole * step ? 'T' : bytes >= whole ? 'G' : 'M';
        var size = bytes / (unit switch { 'T' => whole * step, 'G' => whole, _ => whole / step });

        // Without a decimal place, a drive of 1.8 TB would be 2.
        return size.ToString("F" + (unit == 'T' ? Math.Max(1, decimals) : unit == 'M' ? 0 : decimals), CultureInfo.InvariantCulture)
            + $" {unit}{(sizes == "GiB" ? "iB" : "B")}";
    }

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

    /// <summary>A maker and a name, without what makers forgot to fill in, and without the maker twice.</summary>
    private static string Named(string first, string second)
    {
        static string Known(string text) => text.StartsWith("To be filled", StringComparison.OrdinalIgnoreCase) || text is "System manufacturer" or "System Product Name" or "Default string" ? "" : text;
        var (maker, name) = (Known(Bios(first)), Known(Bios(second)));
        return name.StartsWith(maker, StringComparison.OrdinalIgnoreCase) ? name : $"{maker} {name}".Trim();
    }

    private static string OfWindows(string name) => OperatingSystem.IsWindows()
        ? Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", name, null), CultureInfo.InvariantCulture) ?? "" : "";

    /// <summary>What Windows keeps of the first graphics adapter that has it.</summary>
    private static object? Adapter(string name)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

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

    private static string Speed()
    {
        var speed = OperatingSystem.IsWindows() ? Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "~MHz", null) as int? ?? 0
            : double.TryParse(AfterColon("/proc/cpuinfo", "cpu MHz"), CultureInfo.InvariantCulture, out var found) ? found : 0;
        return speed <= 0 ? "" : (speed / 1000).ToString("0.0", CultureInfo.InvariantCulture) + " GHz";
    }

    private static string Load()
    {
        if (!OperatingSystem.IsWindows() || !GetSystemTimes(out var idle, out var system, out var user))
        {
            return "";
        }

        // A moment is needed to see how much of it the processor works.
        Thread.Sleep(150);
        if (!GetSystemTimes(out var idleNow, out var systemNow, out var userNow))
        {
            return "";
        }

        // The time of the system has the idle time in it.
        var all = systemNow - system + (userNow - user);
        return all <= 0 ? "" : $"{Math.Clamp((all - (idleNow - idle)) * 100 / all, 0, 100)}%";
    }

    private static string Theme() => OperatingSystem.IsWindows()
        ? Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", null) is 0 ? "dark" : "light" : "";

    private static string Contrast() => OperatingSystem.IsWindows()
        && int.TryParse(Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Accessibility\HighContrast", "Flags", null) as string, CultureInfo.InvariantCulture, out var flags) && (flags & 1) != 0 ? "on" : "";

    private static string ScreenReader()
    {
        var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["nvda"] = "NVDA",
            ["jfw"] = "JAWS",
            ["Narrator"] = "Narrator",
            ["ZoomText"] = "ZoomText",
            ["orca"] = "Orca",
        };
        var running = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var process in System.Diagnostics.Process.GetProcesses())
        {
            using (process)
            {
                if (known.TryGetValue(process.ProcessName, out var name))
                {
                    running.Add(name);
                }
            }
        }

        return string.Join(" and ", running);
    }

    // ---- The network.

    private static IEnumerable<NetworkInterface> Online() => NetworkInterface.GetAllNetworkInterfaces().Where(n =>
        n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.GetIPProperties().GatewayAddresses.Count > 0);

    private static string Connection() => string.Join(" and ", Online().Select(n =>
    {
        var kind = n.NetworkInterfaceType switch
        {
            NetworkInterfaceType.Wireless80211 => "Wi-Fi",
            NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2 => "mobile network",
            NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet => "Ethernet",
            NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp => "VPN",
            _ => "network",
        };
        return n.Speed is <= 0 or long.MaxValue ? kind : kind + ", " + (n.Speed >= 1_000_000_000
            ? (n.Speed / 1e9).ToString("0.#", CultureInfo.InvariantCulture) + " Gbps" : (n.Speed / 1_000_000).ToString(CultureInfo.InvariantCulture) + " Mbps");
    }).Distinct());

    private string Traffic()
    {
        var all = Online().Select(n => n.GetIPStatistics()).ToList();
        return all.Count == 0 ? "" : $"{Size(all.Sum(s => s.BytesReceived), 1)} received, {Size(all.Sum(s => s.BytesSent), 1)} sent";
    }

    private static IEnumerable<string> Addresses() => Online().SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address)
        .Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).Select(a => a.ToString()).Distinct();

    private static string Audio()
    {
        // Which one the user chose, and then its name.
        const int GetPreferred = 0x2015;
        if (!OperatingSystem.IsWindows() || waveOutMessage(-1, GetPreferred, out var number, out _) != 0 || number < 0)
        {
            return "";
        }

        var output = new WaveOutput();
        return waveOutGetDevCaps(number, ref output, (uint)Marshal.SizeOf<WaveOutput>()) == 0 ? output.Name : "";
    }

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

    /// <summary>The screens in use, the main one first.</summary>
    private static List<string> Screens()
    {
        var found = new List<string>();
        for (var i = 0u; OperatingSystem.IsWindows(); i++)
        {
            var device = new DisplayDevice { Size = (uint)Marshal.SizeOf<DisplayDevice>() };
            if (!EnumDisplayDevices(null, i, ref device, 0))
            {
                break;
            }

            var mode = new DisplayMode { Size = (ushort)Marshal.SizeOf<DisplayMode>() };
            if ((device.State & IsAttached) != 0 && EnumDisplaySettings(device.Output, CurrentMode, ref mode))
            {
                found.Insert((device.State & IsMain) != 0 ? 0 : found.Count, $"{mode.Width}x{mode.Height}{(mode.Rate > 1 ? $" at {mode.Rate} Hz" : "")}");
            }
        }

        return found;
    }

    private static string Battery() => Power() is { } power
        ? $"{power.Percent}%{((power.Battery & 8) != 0 ? ", charging" : power.IsPluggedIn == 1 ? ", plugged in" : "")}" : "";

    /// <summary>How the battery is, or null without one. 128 is for no battery, and 255 for a computer that can't tell.</summary>
    private static PowerStatus? Power() =>
        OperatingSystem.IsWindows() && GetSystemPowerStatus(out var power) && (power.Battery & 128) == 0 && power.Percent <= 100 ? power : null;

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
    private struct WaveOutput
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

    [LibraryImport("user32")]
    private static partial uint GetDpiForSystem();

    [LibraryImport("winmm")]
    private static partial uint waveOutMessage(nint device, uint message, out int number, out uint flags);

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
    private static extern uint waveOutGetDevCaps(nint device, ref WaveOutput output, uint size);
#pragma warning restore SYSLIB1054
}
