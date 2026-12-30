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
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SystemInfo;

/// <summary>
/// What a Mac tells to anyone who asks, without a permission. Nothing here asks for one.
/// </summary>
/// <param name="root">The folder that everything is in, which is another one in tests.</param>
/// <param name="ask">Runs a command that takes a while, or gives what it said a moment ago.</param>
/// <param name="now">Runs one that answers at once.</param>
internal sealed partial class MacComputer(string root, Func<string, string[], string> ask, Func<string, string[], string> now) : Computer
{
    /// <summary>Apple tells the name of a version nowhere on the computer where a program could look it up.</summary>
    private static readonly Dictionary<string, string> _names = new(StringComparer.Ordinal) { ["14"] = "Sonoma", ["15"] = "Sequoia", ["26"] = "Tahoe", ["27"] = "Golden Gate" };

    private static readonly string[] _fixed =
    [
        "kern.osproductversion", "kern.osversion", "kern.boottime", "machdep.cpu.brand_string", "hw.memsize", "hw.physicalcpu", "hw.cpufrequency", "hw.l1icachesize", "hw.l1dcachesize", "hw.l2cachesize", "hw.l3cachesize",
        .. from level in new[] { "0", "1", "2" } from name in new[] { "physicalcpu", "l1icachesize", "l1dcachesize", "l2cachesize", "cpusperl2" } select $"hw.perflevel{level}.{name}",
    ];

    /// <summary>What stays as it is while the computer is on. -i passes over what this Mac doesn't have.</summary>
    private readonly Lazy<Dictionary<string, string>> _known = new(() => Pairs(now("sysctl", ["-i", .. _fixed])));

    public override string System => "macOS";

    public override string Release => Known("kern.osproductversion");

    public override string Version => _names.GetValueOrDefault(Release.Split('.')[0], "");

    public override string Build => Known("kern.osversion");

    /// <summary>When the Mac was set up, which an update doesn't change.</summary>
    public override DateTime? Installed => File.Exists(Path.Combine(root, SetUp)) ? File.GetLastWriteTime(Path.Combine(root, SetUp)) : null;

    private const string SetUp = "private/var/db/.AppleSetupDone";

    public override string Model => Text(Hardware, "machine_name") is { Length: > 0 } name ? $"Apple {name} ({Text(Hardware, "machine_model")})" : "";

    public override string Firmware => Text(Hardware, "boot_rom_version");

    public override (string Maker, string Version, string Date) FirmwareParts => Firmware.Length > 0 ? ("Apple", Firmware, "") : ("", "", "");

    public override string Case => Text(Hardware, "machine_name") switch
    {
        "" => "",
        var name when name.Contains("Book", StringComparison.Ordinal) => "laptop",
        var name when name.StartsWith("iMac", StringComparison.Ordinal) => "all-in-one",
        _ => "desktop",
    };

    // ---- The processor.

    public override string Processor => Known("machdep.cpu.brand_string");

    public override int Cores => (int)Count("hw.physicalcpu");

    /// <summary>Those of Apple's own processors are in levels, the fastest first. One of Intel has only one kind.</summary>
    public override (int Fast, int Saving) CoreKinds => ((int)Count("hw.perflevel0.physicalcpu"), (int)Count("hw.perflevel1.physicalcpu")) is ( > 0, > 0) and var kinds ? kinds : default;

    /// <summary>Only those from Intel tell it.</summary>
    public override double Speed => Count("hw.cpufrequency") / 1e9;

    public override (long First, long Second, long Third) Caches
    {
        get
        {
            // Apple's have fast and frugal cores, each kind with caches of its own.
            var (first, second) = (0L, 0L);
            for (var level = 0; Count($"hw.perflevel{level}.physicalcpu") is > 0 and var cores; level++)
            {
                first += cores * (Count($"hw.perflevel{level}.l1icachesize") + Count($"hw.perflevel{level}.l1dcachesize"));
                var sharers = Math.Max(1, Count($"hw.perflevel{level}.cpusperl2"));
                second += (cores + sharers - 1) / sharers * Count($"hw.perflevel{level}.l2cachesize");
            }

            return first > 0 ? (first, second, Count("hw.l3cachesize"))
                : (Cores * (Count("hw.l1icachesize") + Count("hw.l1dcachesize")), Cores * Count("hw.l2cachesize"), Count("hw.l3cachesize"));
        }
    }

    public override (long Busy, long All)? Work()
    {
        // Not in tests, which have a computer of their own.
        var ticks = new uint[4];
        var length = ticks.Length;
        if (root != "/" || host_statistics(_host.Value, CpuLoad, ticks, ref length) != 0)
        {
            return null;
        }

        // For programs, for the system, idle, and for programs that give way.
        return (ticks[0] + (long)ticks[1] + ticks[3], ticks[0] + (long)ticks[1] + ticks[2] + ticks[3]);
    }

    public override string LoadAverage() => string.Join(", ", Pairs(now("sysctl", ["vm.loadavg"])).GetValueOrDefault("vm.loadavg", "").Trim('{', '}', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries));

    public override TimeSpan Up() => StartedAt().Match(Known("kern.boottime")) is { Success: true } at && long.TryParse(at.Groups[1].ValueSpan, CultureInfo.InvariantCulture, out var seconds)
        ? DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeSeconds(seconds) : base.Up();

    // ---- The graphics and the screens.

    private List<JsonElement> Cards => Items("SPDisplaysDataType");

    public override IReadOnlyList<string> Graphics => [.. Cards.Select(c => (Name: Text(c, "sppci_model"), Cores: Text(c, "sppci_cores"))).Where(c => c.Name.Length > 0)
        .Select(c => c.Cores.Length > 0 ? $"{c.Name} with {c.Cores} cores" : c.Name)];

    /// <summary>Those of Apple use the memory of the computer, so they have none of their own.</summary>
    public override long GraphicsMemory => Cards.Select(c => Size(Text(c, "spdisplays_vram") is { Length: > 0 } own ? own : Text(c, "_spdisplays_vram"))).DefaultIfEmpty().Max();

    public override int? GraphicsLoad() => InUse().Match(now("ioreg", ["-rc", "IOAccelerator", "-d1"])) is { Success: true } load ? int.Parse(load.Groups[1].ValueSpan, CultureInfo.InvariantCulture) : null;

    /// <summary>The screens in use, the main one first.</summary>
    private List<JsonElement> InUseNow => [.. Cards.SelectMany(c => Children(c, "spdisplays_ndrvs")).Where(s => Text(s, "spdisplays_online") != "spdisplays_no").OrderByDescending(s => Text(s, "spdisplays_main") == "spdisplays_yes")];

    /// <summary>What the screen has, and not what the system draws, which can be more.</summary>
    private static (int Width, int Height) Dots(JsonElement screen) => Pair(Text(screen, "spdisplays_pixelresolution")) is { Width: > 0 } own ? own : Pair(Text(screen, "_spdisplays_pixels"));

    private static (int Width, int Height) Pair(string text) => Numbers().Match(text) is { Success: true } pair
        ? (int.Parse(pair.Groups[1].ValueSpan, CultureInfo.InvariantCulture), int.Parse(pair.Groups[2].ValueSpan, CultureInfo.InvariantCulture)) : default;

    public override IReadOnlyList<string> Screens() => [.. InUseNow.Select(s => (Size: Dots(s), Rate: Hertz().Match(Text(s, "_spdisplays_resolution")))).Where(s => s.Size.Width > 0)
        .Select(s => $"{s.Size.Width}x{s.Size.Height}" + (s.Rate.Success ? $" at {Math.Round(double.Parse(s.Rate.Groups[1].ValueSpan, CultureInfo.InvariantCulture))} Hz" : ""))];

    public override IReadOnlyList<string> Monitors() => [.. InUseNow.Select(s => Text(s, "spdisplays_connection_type") == "spdisplays_internal" ? "built-in screen" : Text(s, "_name")).Where(n => n.Length > 0)];

    public override string Scale() => InUseNow is [var main, ..] && Pair(Text(main, "_spdisplays_pixels")).Width is > 0 and var drawn && Pair(Text(main, "_spdisplays_resolution")).Width is > 0 and var shown
        ? $"{(int)Math.Round(100.0 * drawn / shown)}%" : "";

    /// <summary>The setting is only there while it is dark.</summary>
    public override string Theme() => now("defaults", ["read", "-g", "AppleInterfaceStyle"]).Trim() == "Dark" ? "dark" : "light";

    public override string Contrast() => now("defaults", ["read", "com.apple.universalaccess", "increaseContrast"]).Trim() == "1" ? "on" : "";

    // ---- The memory.

    public override (long Total, long Free) Memory()
    {
        var total = Count("hw.memsize");
        var text = now("vm_stat", []);
        var pages = Pairs(text);
        if (total == 0 || PageSize().Match(text) is not { Success: true } size)
        {
            return (total, 0);
        }

        // As Activity Monitor counts it: files that are kept in case they are wanted again are free.
        long Pages(string name) => long.TryParse(pages.GetValueOrDefault(name, "").TrimEnd('.'), CultureInfo.InvariantCulture, out var count) ? count : 0;
        var used = Math.Max(0, Pages("Anonymous pages") - Pages("Pages purgeable")) + Pages("Pages wired down") + Pages("Pages occupied by compressor");
        return (total, Math.Max(0, total - (used * long.Parse(size.Groups[1].ValueSpan, CultureInfo.InvariantCulture))));
    }

    public override (long Total, long Used) Swap() => Lent().Match(now("sysctl", ["vm.swapusage"])) is { Success: true } swap ? (Size(swap.Groups[1].Value), Size(swap.Groups[2].Value)) : default;

    /// <summary>One for each module, or a single one that is soldered in.</summary>
    private List<JsonElement> Modules => [.. Items("SPMemoryDataType").SelectMany(m => Children(m, "_items") is { Count: > 0 } all ? all : [m])];

    private static bool IsThere(JsonElement module) => Text(module, "dimm_type") is { Length: > 0 } kind && !kind.Contains("empty", StringComparison.OrdinalIgnoreCase);

    public override string MemoryKind => Modules.Find(IsThere) is { ValueKind: JsonValueKind.Object } module
        ? string.Join(", ", new[] { Text(module, "dimm_type"), Text(module, "dimm_speed").Replace("MHz", "MT/s", StringComparison.Ordinal) }.Where(t => t.Length > 0)) : "";

    /// <summary>Not for memory that is part of the processor, which has no modules.</summary>
    public override (int Used, int Slots) MemoryModules => Modules.FindAll(m => Text(m, "dimm_size").Length > 0) is { Count: > 0 } all ? (all.Count(IsThere), all.Count) : default;

    public override string MemoryMaker => string.Join(" and ", Modules.Where(IsThere).Select(m => Text(m, "dimm_manufacturer")).Where(m => m.Length > 0 && !m.StartsWith("0x", StringComparison.Ordinal)).Distinct());

    // ---- The drives.

    public override IReadOnlyList<string> OpticalDrives() => [.. Items("SPDiscBurningDataType").Select(d => Text(d, "_name")).Where(n => n.Length > 0)];

    public override IReadOnlyList<Disk> Disks() => [.. DisksOf("SPNVMeDataType", static _ => "NVMe SSD"),
        .. DisksOf("SPSerialATADataType", static d => Text(d, "spsata_medium_type").Contains("Solid", StringComparison.OrdinalIgnoreCase) ? "SATA SSD" : "hard drive")];

    private IEnumerable<Disk> DisksOf(string kind, Func<JsonElement, string> kindOf) => Items(kind).SelectMany(c => Children(c, "_items")).Where(d => Number(d, "size_in_bytes") > 0)
        .Select(d => new Disk(Text(d, "device_model") is { Length: > 0 } model ? model : Text(d, "_name"), Number(d, "size_in_bytes"), kindOf(d)));

    /// <summary>The system's own parts are left out, since they share the space of the first.</summary>
    private List<(string Place, string Disk)> Volumes => [.. Items("SPStorageDataType")
        .Where(v => v.TryGetProperty("physical_drive", out var drive) && Text(drive, "is_internal_disk") == "yes").Select(v => (Text(v, "mount_point"), Container().Match(Text(v, "bsd_name")).Value))
        .Where(v => v.Item1.StartsWith("/Volumes/", StringComparison.Ordinal) || v.Item1 == "/")];

    public override IReadOnlyList<string> Places() => ["/", .. Volumes.Select(v => v.Place).Where(p => p != "/").Order(StringComparer.Ordinal)];

    /// <summary>Volumes of one drive share its space, so it would be counted twice.</summary>
    public override bool IsWithinAnother(string place)
    {
        var all = Volumes;
        var disk = all.Find(v => v.Place == place).Disk;
        return place != "/" && disk is { Length: > 0 } && Places().TakeWhile(p => p != place).Any(p => all.Exists(v => v.Place == p && v.Disk == disk));
    }

    // ---- The rest.

    private string Sound(string of) => Items("SPAudioDataType").SelectMany(a => Children(a, "_items")).Where(d => Text(d, of) == "spaudio_yes").Select(d => Text(d, "_name")).FirstOrDefault("");

    public override string Audio() => Sound("coreaudio_default_audio_output_device");

    public override string Microphone() => Sound("coreaudio_default_audio_input_device");

    public override Battery? Battery()
    {
        var text = now("pmset", ["-g", "batt"]);
        if (Charge().Match(text) is not { Success: true } charge)
        {
            return null;
        }

        var health = Items("SPPowerDataType").Select(p => p.TryGetProperty("sppower_battery_health_info", out var its) ? its : default).FirstOrDefault(p => p.ValueKind == JsonValueKind.Object);
        var state = charge.Groups[2].Value;
        return new(int.Parse(charge.Groups[1].ValueSpan, CultureInfo.InvariantCulture), state is "charging" or "finishing charge", text.Contains("'AC Power'", StringComparison.Ordinal))
        {
            Left = state == "discharging" && TimeLeft().Match(text) is { Success: true } left
                ? new TimeSpan(int.Parse(left.Groups[1].ValueSpan, CultureInfo.InvariantCulture), int.Parse(left.Groups[2].ValueSpan, CultureInfo.InvariantCulture), 0) : null,
            Health = int.TryParse(Text(health, "sppower_battery_health_maximum_capacity").TrimEnd('%'), CultureInfo.InvariantCulture, out var percent) ? percent : null,
            Cycles = Number(health, "sppower_battery_cycle_count") is > 0 and var cycles ? (int)cycles : null,
        };
    }

    /// <summary>The number that Activity Monitor shows. The usual one counts what all programs share too.</summary>
    public override long OwnMemory() => Used(9) ?? base.OwnMemory();

    public override long MostOwnMemory() => Used(30) ?? base.MostOwnMemory();

    private static long? Used(int which)
    {
        var usage = new ulong[37];
        return OperatingSystem.IsMacOS() && proc_pid_rusage(Environment.ProcessId, 4, usage) == 0 ? (long)usage[which] : null;
    }

    public override string PowerPlan() => Plan().Match(now("pmset", ["-g"])) switch
    {
        { Success: false } => "",
        var plan => (plan.Groups[1].Value, plan.Groups[2].Value) switch { ("powermode", "2") => "high power", (_, "1") => "low power", _ => "automatic" },
    };

    private static readonly string[] _packages = ["opt/homebrew/Cellar", "opt/homebrew/Caskroom", "usr/local/Cellar", "usr/local/Caskroom"];

    /// <summary>Those of Homebrew, which has a folder for each.</summary>
    public override string Packages()
    {
        var count = _packages.Select(f => Path.Combine(root, f)).Where(Directory.Exists)
            .Sum(f => Directory.EnumerateDirectories(f).Count(d => !Path.GetFileName(d).StartsWith('.')));
        return count > 0 ? $"{count} (Homebrew)" : "";
    }

    public override bool IsWireless(string network) => Regex.IsMatch(ask("/usr/sbin/networksetup", ["-listallhardwareports"]), $@"^Hardware Port: Wi-Fi\s+Device: {Regex.Escape(network)}\s*$", RegexOptions.Multiline);

    // ---- Reading what the commands say.

    private JsonElement Hardware => Items("SPHardwareDataType") is [var first, ..] ? first : default;

    private List<JsonElement> Items(string kind)
    {
        try
        {
            using var all = JsonDocument.Parse(ask("/usr/sbin/system_profiler", ["-json", kind]));
            return Children(all.RootElement.Clone(), kind);
        }
        catch (JsonException)
        {
            // It said nothing, or something else.
            return [];
        }
    }

    private static List<JsonElement> Children(JsonElement of, string name) =>
        of.ValueKind == JsonValueKind.Object && of.TryGetProperty(name, out var all) && all.ValueKind == JsonValueKind.Array ? [.. all.EnumerateArray().Where(c => c.ValueKind == JsonValueKind.Object)] : [];

    private static string Text(JsonElement of, string name) =>
        of.ValueKind == JsonValueKind.Object && of.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()!.Trim() : "";

    private static long Number(JsonElement of, string name) =>
        of.ValueKind == JsonValueKind.Object && of.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : 0;

    private string Known(string name) => _known.Value.GetValueOrDefault(name, "");

    private long Count(string name) => long.TryParse(Known(name), CultureInfo.InvariantCulture, out var number) ? number : 0;

    /// <summary>Such as 1536 MB or 2048.00M.</summary>
    private static long Size(string text) => Amount().Match(text) is { Success: true } size
        ? (long)(double.Parse(size.Groups[1].ValueSpan, CultureInfo.InvariantCulture) * (size.Groups[2].Value switch { "G" => 1L << 30, "K" => 1L << 10, _ => 1L << 20 })) : 0;

    private static Dictionary<string, string> Pairs(string text)
    {
        var known = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in text.Split('\n').Where(l => l.Contains(':', StringComparison.Ordinal)))
        {
            var at = line.IndexOf(':', StringComparison.Ordinal);
            known.TryAdd(line[..at].Trim(), line[(at + 1)..].Trim());
        }

        return known;
    }

    [GeneratedRegex(@"\bsec = (\d+)")]
    private static partial Regex StartedAt();

    [GeneratedRegex(@"""Device Utilization %""=(\d+)")]
    private static partial Regex InUse();

    [GeneratedRegex(@"(\d{3,5}) ?x ?(\d{3,5})")]
    private static partial Regex Numbers();

    [GeneratedRegex(@"@ ?([\d.]+) ?Hz")]
    private static partial Regex Hertz();

    [GeneratedRegex(@"page size of (\d+) bytes")]
    private static partial Regex PageSize();

    [GeneratedRegex(@"total = (\S+)\s+used = (\S+)")]
    private static partial Regex Lent();

    [GeneratedRegex(@"^disk\d+")]
    private static partial Regex Container();

    [GeneratedRegex(@"InternalBattery.*?\t(\d+)%; ([^;]+);")]
    private static partial Regex Charge();

    [GeneratedRegex(@"(\d+):(\d\d) remaining")]
    private static partial Regex TimeLeft();

    [GeneratedRegex(@"^\s*(powermode|lowpowermode)\s+(\d)", RegexOptions.Multiline)]
    private static partial Regex Plan();

    [GeneratedRegex(@"^([\d.]+) ?([GMK])")]
    private static partial Regex Amount();

    private const int CpuLoad = 3;

    /// <summary>Asked for once, since each time gives something that would have to be given back.</summary>
    private static readonly Lazy<uint> _host = new(static () => mach_host_self());

    [LibraryImport("libSystem.dylib")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial uint mach_host_self();

    // In form 4 it tells 37 numbers. The one at 9 is the footprint, and the one at 30 the most that it was.
    [LibraryImport("libSystem.dylib")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int proc_pid_rusage(int process, int form, [Out] ulong[] usage);

    [LibraryImport("libSystem.dylib")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int host_statistics(uint host, int kind, [Out] uint[] values, ref int length);
}
