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
using AppleCat.Core;

namespace SystemInfo;

/// <summary>
/// Reads what Linux has in files about the computer. The few things that only the desktop knows are
/// asked of its own commands.
/// </summary>
/// <param name="root">Where the files are, which is / but for tests.</param>
/// <param name="ask">Runs a command and gives what it writes, or nothing.</param>
/// <param name="nvidia">A stand-in for the driver in tests.</param>
internal sealed partial class LinuxComputer(string root, Func<string, string[], string> ask, INvidia? nvidia = null) : Computer, IDisposable
{
    /// <summary>Not in tests, which have a computer of their own.</summary>
    private readonly INvidia? _nvidia = nvidia ?? (root == "/" ? new Nvidia(largest: true) : null);

    /// <summary>Where systems keep the names of all cards.</summary>
    private static readonly string[] _cardLists = ["usr/share/hwdata/pci.ids", "usr/share/misc/pci.ids"];

    private readonly Dictionary<string, string> _release = Pairs(Lines(root, "etc/os-release"), '=');
    private Firmware? _table;

    public override string System => Of(_release, "NAME") is { Length: > 0 } name ? name : "Linux";

    public override string Release => Of(_release, "VERSION_ID") is { Length: > 0 } version ? version : Of(_release, "BUILD_ID") == "rolling" ? "rolling" : "";

    public override string Edition => Of(_release, "VARIANT");

    public override string Version => Of(_release, "VERSION_CODENAME") is { Length: > 0 } name ? char.ToUpperInvariant(name[0]) + name[1..] : "";

    public override string Build => Text("proc/sys/kernel/osrelease");

    public override string Model => Text("sys/class/dmi/id/product_name") is { Length: > 0 } name

        // Lenovo has a number as the name, and the name as the version.
        ? Named(Text("sys/class/dmi/id/sys_vendor"), Text("sys/class/dmi/id/sys_vendor") == "LENOVO" && Text("sys/class/dmi/id/product_version") is { Length: > 0 } better ? better : name)
        : Text("sys/firmware/devicetree/base/model");

    public override string Board => Named(Text("sys/class/dmi/id/board_vendor"), Text("sys/class/dmi/id/board_name"));

    public override string Firmware => Named(Text("sys/class/dmi/id/bios_version"), Text("sys/class/dmi/id/bios_date"));

    public override (string Maker, string Name, string Version) BoardParts =>
        (Text("sys/class/dmi/id/board_vendor"), Text("sys/class/dmi/id/board_name"), Text("sys/class/dmi/id/board_version"));

    public override (string Maker, string Version, string Date) FirmwareParts =>
        (Text("sys/class/dmi/id/bios_vendor"), Text("sys/class/dmi/id/bios_version"), Text("sys/class/dmi/id/bios_date"));

    public override string Case => SystemInfo.Firmware.CaseOf((int)Number("sys/class/dmi/id/chassis_type"));

    public override string SecureBoot => Bytes("sys/firmware/efi/efivars/SecureBoot-8be4df61-93ca-11d2-aa0d-00e098032b8c") is [_, _, _, _, var state] ? state == 1 ? "on" : "off" : "";

    // ---- The processor.

    public override string Processor => Of(Pairs(Lines("proc/cpuinfo"), ':'), "model name") is { Length: > 0 } name ? name : Text("proc/device-tree/model");

    public override int Cores
    {
        get
        {
            var cores = new HashSet<(string, string)>();
            var chip = "";
            foreach (var line in Lines("proc/cpuinfo"))
            {
                if (line.StartsWith("physical id", StringComparison.Ordinal))
                {
                    chip = After(line, ':');
                }
                else if (line.StartsWith("core id", StringComparison.Ordinal))
                {
                    cores.Add((chip, After(line, ':')));
                }
            }

            if (cores.Count == 0)
            {
                foreach (var cpu in Folders("sys/devices/system/cpu"))
                {
                    if (Text(cpu + "/topology/core_id") is { Length: > 0 } id)
                    {
                        cores.Add((Text(cpu + "/topology/physical_package_id"), id));
                    }
                }
            }

            return cores.Count;
        }
    }

    public override double Speed => Number("sys/devices/system/cpu/cpu0/cpufreq/base_frequency") is > 0 and var usual ? usual / 1e6
        : Number("sys/devices/system/cpu/cpu0/acpi_cppc/nominal_freq") / 1000.0;

    public override string Socket => Table.Socket;

    public override int Bus => Table.Bus;

    public override (long First, long Second, long Third) Caches
    {
        get
        {
            // Each thread lists all that it uses, so one that several share comes several times.
            var known = new HashSet<(string Level, string Kind, string Users)>();
            var sizes = new long[4];
            foreach (var cache in Folders("sys/devices/system/cpu").Where(c => char.IsAsciiDigit(c[^1])).SelectMany(c => Folders(c + "/cache")).Where(c => c.Contains("/index", StringComparison.Ordinal)))
            {
                var (level, size) = ((int)Number(cache + "/level"), Text(cache + "/size"));
                if (level is >= 1 and <= 3 && size.Length > 1 && known.Add((Text(cache + "/level"), Text(cache + "/type"), Text(cache + "/shared_cpu_list")))
                    && long.TryParse(size[..^1], CultureInfo.InvariantCulture, out var number))
                {
                    sizes[level] += number << (size[^1] == 'M' ? 20 : 10);
                }
            }

            return (sizes[1], sizes[2], sizes[3]);
        }
    }

    public override double SpeedNow() => Lines("proc/cpuinfo").Where(l => l.StartsWith("cpu MHz", StringComparison.Ordinal))
        .Select(l => double.TryParse(After(l, ':'), CultureInfo.InvariantCulture, out var speed) ? speed / 1000 : 0).DefaultIfEmpty().Average();

    public override (long Busy, long All)? Work()
    {
        // The times of user, nice, system, idle, waiting for a drive, and others. Those of guests are in the first.
        var times = (Lines("proc/stat").FirstOrDefault() ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Take(8)
            .Select(t => long.TryParse(t, CultureInfo.InvariantCulture, out var time) ? time : 0).ToList();
        return times.Count < 5 ? null : (times.Sum() - times[3] - times[4], times.Sum());
    }

    public override double? Temperature()
    {
        foreach (var sensor in Folders("sys/class/hwmon"))
        {
            if (Text(sensor + "/name") is "coretemp" or "k10temp" or "zenpower" or "cpu_thermal" && Number(sensor + "/temp1_input") is > 0 and var heat)
            {
                return heat / 1000.0;
            }
        }

        return null;
    }

    public override string LoadAverage() => string.Join(", ", Text("proc/loadavg").Split(' ').Take(3));

    // ---- Graphics.

    private IEnumerable<string> Cards => Folders("sys/class/drm").Where(c => c[(c.LastIndexOf('/') + 1)..] is ['c', 'a', 'r', 'd', .. var number] && number.All(char.IsAsciiDigit)).Select(c => c + "/device");

    private sealed record Adapter(string Path, bool Nvidia);

    private Adapter? _graphics;

    private Adapter Card => LazyInitializer.EnsureInitialized(ref _graphics, ChooseCard);

    private Adapter ChooseCard()
    {
        var cards = Cards.Where(c => !Of(Pairs(Lines(c + "/uevent"), '='), "DRIVER").StartsWith("faux", StringComparison.Ordinal));
        var best = cards.Select(c => (Path: c, Total: Number(c + "/mem_info_vram_total"))).OrderByDescending(c => c.Total).FirstOrDefault();
        var own = _nvidia?.Memory.Total ?? 0;
        return own > best.Total || (best.Total == 0 && _nvidia?.Name is { Length: > 0 })
            ? new("", true) : new(best.Path ?? "", false);
    }

    public override IReadOnlyList<string> Graphics
    {
        get
        {
            if (Card.Nvidia)
            {
                return [_nvidia!.Name];
            }

            var info = CardInfo;
            var id = Of(info, "PCI_ID").ToLowerInvariant().Split(':');
            if (Card.Path.Length == 0 || Of(info, "DRIVER") == "nvidia" || id is ["10de", _])
            {
                var own = Folders("proc/driver/nvidia/gpus").Select(g => Of(Pairs(Lines(g + "/information"), ':'), "Model")).Where(m => m.Length > 0).ToList();
                if (own.Count == 1)
                {
                    return own;
                }
            }

            if (id.Length != 2)
            {
                return [];
            }

            var known = _cardLists.FirstOrDefault(f => File.Exists(Path.Combine(root, f)));
            var name = known is null ? Maker(id[0], "") : NameOf(Lines(known), id[0], id[1]);
            return name.Length > 0 ? [name] : [];
        }
    }

    /// <summary>Finds a card in the list of all, where a maker's cards come after it, each with a tab in front.</summary>
    private static string NameOf(IEnumerable<string> list, string maker, string card)
    {
        var name = "";
        foreach (var line in list)
        {
            if (name.Length == 0)
            {
                name = line.StartsWith(maker + "  ", StringComparison.OrdinalIgnoreCase) ? Maker(maker, line[6..]) : "";
            }
            else if (line.Length > 0 && line[0] is not ('\t' or '#'))
            {
                break;
            }
            else if (line.StartsWith($"\t{card}  ", StringComparison.OrdinalIgnoreCase))
            {
                // What people call it is in brackets, after the name of the chip.
                var (from, to) = (line.IndexOf('[', StringComparison.Ordinal), line.LastIndexOf(']'));
                return $"{name} {(from > 0 && to > from ? line[(from + 1)..to] : line[7..])}";
            }
        }

        return name;
    }

    private static string Maker(string id, string name) => id switch { "10de" => "NVIDIA", "1002" => "AMD", "8086" => "Intel", _ => name.Trim() };

    private Dictionary<string, string> CardInfo => Card.Path.Length > 0 ? Pairs(Lines(Card.Path + "/uevent"), '=') : [];

    private long CardNumber(string name) => Card.Path.Length > 0 ? Number(Card.Path + "/" + name) : 0;

    public override long GraphicsMemory => Card.Nvidia ? _nvidia!.Memory.Total : CardNumber("mem_info_vram_total");

    public override long GraphicsMemoryUsed() => Card.Nvidia ? _nvidia!.Memory.Used : CardNumber("mem_info_vram_used");

    public override int? GraphicsLoad() => Card.Nvidia ? _nvidia!.Load
        : Card.Path.Length > 0 && int.TryParse(Text(Card.Path + "/gpu_busy_percent"), CultureInfo.InvariantCulture, out var load) ? load : null;

    private string? Sensors => Card.Path.Length == 0 ? null : Folders(Card.Path + "/hwmon").FirstOrDefault(s => Text(s + "/name") is "amdgpu" or "radeon" or "nouveau" or "i915" or "xe");

    private double? Measured(string name, double unit) => Sensors is { } at && Number($"{at}/{name}") is > 0 and var value ? value / unit : null;

    public override double? GraphicsTemperature() => Card.Nvidia ? _nvidia!.Temperature : Measured("temp1_input", 1000);

    public override double? GraphicsPower() => Card.Nvidia ? _nvidia!.Power : Measured("power1_average", 1e6) ?? Measured("power1_input", 1e6);

    public override string GraphicsFan() => Card.Nvidia ? _nvidia!.Fan is { } fan ? $"{fan}%" : ""
        : Measured("fan1_input", 1) is { } turns ? $"{turns} rpm" : "";

    public override double GraphicsSpeed() => Card.Nvidia ? _nvidia!.Speed ?? 0 : Measured("freq1_input", 1e9) ?? 0;

    public void Dispose() => _nvidia?.Dispose();

    public override string GraphicsDriver => Card.Nvidia || Of(CardInfo, "DRIVER") == "nvidia"
        ? Named("nvidia", Text("sys/module/nvidia/version")) : Of(CardInfo, "DRIVER");

    // ---- Memory and drives.

    public override (long Total, long Free) Memory()
    {
        var known = Pairs(Lines("proc/meminfo"), ':');
        return (Kilobytes(known, "MemTotal"), Kilobytes(known, "MemAvailable"));
    }

    /// <summary>Its own, and not what all programs share. That would be there without it too.</summary>
    public override long OwnMemory()
    {
        var known = Pairs(Lines("proc/self/status"), ':');
        return Kilobytes(known, "RssAnon") + Kilobytes(known, "RssShmem") + Kilobytes(known, "VmSwap") is > 0 and var own ? own : base.OwnMemory();
    }

    public override (long Total, long Used) Swap()
    {
        var known = Pairs(Lines("proc/meminfo"), ':');
        return (Kilobytes(known, "SwapTotal"), Kilobytes(known, "SwapTotal") - Kilobytes(known, "SwapFree"));
    }

    private static long Kilobytes(Dictionary<string, string> known, string name) =>
        long.TryParse(Of(known, name).Split(' ')[0], CultureInfo.InvariantCulture, out var size) ? size * 1024 : 0;

    /// <summary>Only root may read this, on most computers.</summary>
    private Firmware Table => _table ??= SystemInfo.Firmware.Read(Bytes("sys/firmware/dmi/tables/DMI"));

    public override string MemoryKind => Table.MemoryKind;

    public override (int Used, int Slots) MemoryModules => (Table.Modules, Table.Slots);

    public override string MemoryMaker => Table.MemoryMaker;

    public override long MemoryMost => Table.MemoryMost;

    public override IReadOnlyList<string> OpticalDrives() => [.. Folders("sys/block").Where(d => d.Contains("/sr", StringComparison.Ordinal))
        .Select(d => Named(Text(d + "/device/vendor"), Text(d + "/device/model"))).Where(n => n.Length > 0)];

    public override IReadOnlyList<Disk> Disks()
    {
        var found = new List<Disk>();
        foreach (var disk in Folders("sys/block"))
        {
            // Those without a model aren't things: files used as drives, parts of others, and the like.
            var name = disk[(disk.LastIndexOf('/') + 1)..];
            if (Text(disk + "/device/model") is { Length: > 0 } model && !name.StartsWith("sr", StringComparison.Ordinal) && Number(disk + "/size") is > 0 and var size)
            {
                var kind = name.StartsWith("nvme", StringComparison.Ordinal) ? "NVMe SSD" : Text(disk + "/queue/rotational") == "1" ? "hard drive" : name.StartsWith("mmc", StringComparison.Ordinal) ? "memory card" : "SSD";

                // The size is in blocks of 512 bytes, whatever those of the drive are.
                found.Add(new(model, size * 512, kind));
            }
        }

        return found;
    }

    public override IReadOnlyList<string> Places()
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var mount in Lines("proc/mounts").Select(l => l.Split(' ')).Where(m => m.Length > 2))
        {
            // One drive can be in several places. The shortest is the one that people know.
            var (device, place) = (mount[0], mount[1].Replace("\\040", " ", StringComparison.Ordinal));
            if (mount[2] == "zfs")
            {
                // Its drives have a name of their own, and many places.
                device = "/dev/zfs/" + device.Split('/')[0];
            }

            if (device.StartsWith("/dev/", StringComparison.Ordinal) && !device.StartsWith("/dev/loop", StringComparison.Ordinal) && mount[2] is not ("squashfs" or "iso9660")
                && (!found.TryGetValue(device, out var before) || place.Length < before.Length))
            {
                found[device] = place;
            }
        }

        return found.Count == 0 ? ["/"] : [.. found.Values.Order(StringComparer.Ordinal)];
    }

    /// <summary>Drives that are put in, and folders of people, are in places such as /run/media/jane/Photos.</summary>
    public override string PlaceName(string place) => place.Split('/', StringSplitOptions.RemoveEmptyEntries) switch
    {
        ["run", "media", _, .., var name] => name,
        ["run", "media", _] => "/run/media",
        ["media", _, .., var name] => name,
        ["home", _, .., var name] => name,
        ["var", "home", _, .., var name] => name,
        ["home", _] or ["var", "home", _] => "/home",
        _ => place,
    };

    // ---- Screens and the desktop.

    private IEnumerable<(string Folder, ScreenFacts? Facts)> Connected() => Folders("sys/class/drm").Where(o => Text(o + "/status") == "connected" && Text(o + "/enabled") != "disabled")
        .Select(o => (o, ScreenFacts.Read(Bytes(o + "/edid"))));

    public override IReadOnlyList<string> Screens() => [.. Connected().Select(s => s.Facts is { Width: > 0 } facts
        ? $"{facts.Width}x{facts.Height}{(facts.Rate > 1 ? $" at {facts.Rate} Hz" : "")}" : Text(s.Folder + "/modes").Split('\n')[0]).Where(s => s.Length > 0)];

    public override IReadOnlyList<string> Monitors() => [.. Connected().Select(s => s.Facts?.ToString() ?? "").Where(s => s.Length > 0)];

    private string Setting(string where, string name) => ask("gsettings", ["get", where, name]).Trim().Trim('\'');

    public override string Theme() => Setting("org.gnome.desktop.interface", "color-scheme") switch
    {
        "prefer-dark" => "dark",
        "prefer-light" => "light",
        "default" => Setting("org.gnome.desktop.interface", "gtk-theme").Contains("dark", StringComparison.OrdinalIgnoreCase) ? "dark" : "light",
        _ => "",
    };

    public override string Contrast() => Setting("org.gnome.desktop.a11y.interface", "high-contrast") == "true" ? "on" : "";

    public override string Scale() => double.TryParse(Setting("org.gnome.desktop.interface", "text-scaling-factor"), CultureInfo.InvariantCulture, out var scale) && scale > 0
        ? $"{Math.Round(scale * 100 * (Setting("org.gnome.desktop.interface", "scaling-factor").Split(' ')[^1] is var whole && int.TryParse(whole, out var times) && times > 1 ? times : 1))}%" : "";

    public override string Desktop
    {
        get
        {
            var name = (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "").Split(':')[^1];
            var kind = Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") switch { "wayland" => "Wayland", "x11" => "X11", _ => "" };
            return name.Length > 0 && kind.Length > 0 ? $"{name} on {kind}" : name + kind;
        }
    }

    public override string Audio() => Sound("sink");

    public override string Microphone() => Sound("source");

    /// <summary>The name that people know of the one that is used, from the list of all.</summary>
    private string Sound(string kind)
    {
        var used = ask("pactl", ["get-default-" + kind]).Trim();
        if (used.Length == 0 || used.EndsWith(".monitor", StringComparison.Ordinal))
        {
            return "";
        }

        var isIt = false;
        foreach (var line in ask("pactl", ["list", kind + "s"]).Split('\n').Select(l => l.Trim()))
        {
            if (line.StartsWith("Name: ", StringComparison.Ordinal))
            {
                isIt = line[6..] == used;
            }
            else if (isIt && line.StartsWith("Description: ", StringComparison.Ordinal))
            {
                return line[13..];
            }
        }

        return "";
    }

    // ---- Power.

    public override Battery? Battery()
    {
        var all = Folders("sys/class/power_supply").ToList();

        // That of a mouse or headset has the scope Device.
        var batteries = all.FindAll(b => Text(b + "/type") == "Battery" && Text(b + "/scope") != "Device" && Text(b + "/capacity").Length > 0);
        if (batteries.Count == 0)
        {
            return null;
        }

        // Some laptops have two, used one after the other. All of them together are what is left.
        var battery = batteries[0];
        var states = batteries.Select(b => Text(b + "/status")).ToList();
        var status = states.Contains("Charging") ? "Charging" : states.Contains("Discharging") ? "Discharging" : states[0];
        long Sum(string name) => batteries.Sum(b => Number(b + "/" + name));

        // Some count in energy, and some in charge.
        var (now, full, whole, flow) = Number(battery + "/energy_full") > 0
            ? (Sum("energy_now"), Sum("energy_full"), Sum("energy_full_design"), Sum("power_now"))
            : (Sum("charge_now"), Sum("charge_full"), Sum("charge_full_design"), Sum("current_now"));
        return new(batteries.Count > 1 && full > 0 && now > 0 ? (int)Math.Min(100, now * 100 / full) : (int)Number(battery + "/capacity"), status == "Charging", all.Any(m => Text(m + "/type") != "Battery" && Text(m + "/online") == "1"))
        {
            Left = status == "Discharging" && now > 0 && flow > 0 ? TimeSpan.FromHours((double)now / flow) : null,
            Health = full > 0 && whole > 0 ? (int)Math.Min(100, full * 100 / whole) : null,
            Cycles = Number(battery + "/cycle_count") is > 0 and var cycles ? (int)cycles : null,

            // Both are only told in energy, in millionths of a watt.
            Power = Sum("power_now") is > 0 and var watts ? watts / 1e6 : null,
            Holds = Sum("energy_full") is > 0 and var holds ? holds / 1e6 : null,
        };
    }

    public override string PowerPlan() => Text("sys/firmware/acpi/platform_profile") is { Length: > 0 } plan ? plan.Replace('-', ' ') : "";

    // ---- What is installed.

    public override string Packages()
    {
        (int Count, string With)[] all =
        [
            (Folders("var/lib/pacman/local").Count(), "pacman"),
            (Lines("var/lib/dpkg/status").Count(l => l == "Status: install ok installed"), "dpkg"),
            (Directory.Exists(Path.Combine(root, "usr/lib/sysimage/rpm")) ? ask("rpm", ["-qa"]).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length : 0, "rpm"),
            (Folders("var/lib/flatpak/app").Count(), "Flatpak"),
        ];
        return string.Join(", ", all.Where(a => a.Count > 0).Select(a => $"{a.Count} ({a.With})"));
    }

    public override bool IsWireless(string network) => Directory.Exists(Path.Combine(root, "sys/class/net", network, "wireless"));

    // ---- Reading.

    /// <summary>Runs one of the desktop's commands, which gets a moment and no more.</summary>
    internal static string Run(string command, string[] words)
    {
        // Only the system's own, and none that lies in the folder that AppleCat was started from.
        if (Programs.Find(command) is not { } program)
        {
            return "";
        }

        try
        {
            var start = new global::System.Diagnostics.ProcessStartInfo(program, words) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };

            // In words that can be looked for.
            start.Environment["LC_ALL"] = "C.UTF-8";
            using var process = global::System.Diagnostics.Process.Start(start)!;
            process.StandardInput.Close();
            process.ErrorDataReceived += static (_, _) => { };
            process.BeginErrorReadLine();
            var text = process.StandardOutput.ReadToEndAsync();
            if (text.Wait(TimeSpan.FromSeconds(2)))
            {
                return process.WaitForExit(500) && process.ExitCode == 0 ? text.Result : "";
            }

            process.Kill();
            return "";
        }
        catch (Exception e) when (e is global::System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            // It can't be run after all.
            return "";
        }
    }

    private static string Of(Dictionary<string, string> known, string name) => known.GetValueOrDefault(name, "");

    private static string After(string line, char mark) => line[(line.IndexOf(mark, StringComparison.Ordinal) + 1)..].Trim().Trim('"');

    /// <summary>The first of each name, since a processor's part comes once for every thread.</summary>
    private static Dictionary<string, string> Pairs(IEnumerable<string> lines, char mark)
    {
        var known = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in lines.Where(l => l.Contains(mark, StringComparison.Ordinal)))
        {
            known.TryAdd(line[..line.IndexOf(mark, StringComparison.Ordinal)].Trim(), After(line, mark));
        }

        return known;
    }

    private static string[] Lines(string root, string file)
    {
        try
        {
            return File.ReadAllLines(Path.Combine(root, file));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private string[] Lines(string file) => Lines(root, file);

    private string Text(string file) => string.Join('\n', Lines(file)).Trim(' ', '\n', '\0');

    private long Number(string file) => long.TryParse(Text(file), CultureInfo.InvariantCulture, out var number) ? number : 0;

    private byte[] Bytes(string file)
    {
        try
        {
            return File.ReadAllBytes(Path.Combine(root, file));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>What is in a folder, in order, as paths to go on with.</summary>
    private IEnumerable<string> Folders(string folder)
    {
        try
        {
            return [.. Directory.EnumerateDirectories(Path.Combine(root, folder)).Select(d => $"{folder}/{Path.GetFileName(d)}").Order(StringComparer.Ordinal)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
