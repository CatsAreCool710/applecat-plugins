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

namespace SystemInfo;

/// <summary>Tells about the computer, when the user asks for it.</summary>
public sealed partial class SystemInfoPlugin : IPlugin, IDisposable
{
    private const string Usual = "$os[ $release][ $edition][ $version] ([$build, ]$arch)[, $cpu], $cores threads[, $gpu][, $memory memory][, $storage][, up $uptime]";
    private const string Everything = "$os[ $release][ $edition][ $version] ([$build, ]$arch)[, installed $installed][, packages $packages][, computer $model][, main board $board][, firmware $bios][, a $case][, Secure Boot $secureboot][, starts with $bootmode][, TPM $tpm][, a virtual machine of $virtualmachine][, started by $init]"
        + "[, $cpu][, $physicalcores cores][, $coretypes], $cores threads[, $cpufeatures][, $cpuspeed][, now $cpuspeednow][, socket $cpusocket][, $cpubus times $cpumultiplier][, cache $cpucache][, $cpuload busy][, $cputemp][, load average $loadaverage]"
        + "[, $gpu][, $gpumemory graphics memory][, $gpumemoryused of it in use][, graphics $gpuload busy][, graphics at $gpuspeed][, $gputemp][, $gpupower][, fan at $gpufan][, graphics driver $gpudriver][, neural processor $npu]"
        + "[, $memory memory][, $memorytype][, $memorymodules modules][, made by $memorymaker][, room for $memorymost][, $memoryused in use][, $memoryload][, $memoryfree free][, page file $swap][, $swapused of it in use]"
        + "[, storage $storage][, $alldrives][, drives $disks][, now $diskspeed][, disc drive $opticaldrives][, file system $filesystem][, screens $screens][, monitors $monitors][, HDR $hdr][, brightness $brightness][, scale $scale][, $theme theme][, desktop $desktop][, sound $audio][, microphone $microphone][, camera $camera][, mouse $mouse][, game controller $controller][, Bluetooth $bluetooth]"
        + "[, battery $battery][, $batterytime left][, battery health $batteryhealth][, charged $batterycycles times][, holds $batterysize][, $batterypower now][, power plan $powerplan][, up $uptime][, longest $uptimerecord][, $processes processes][, $threads threads in all][, $handles handles][, .NET $dotnet][, AppleCat $appversion uses $appmemory][, at most $apppeak][, $appcpu of the processor][, in $terminal][, open for $appuptime]";

    /// <summary>A Mac is only offered what it can tell.</summary>
    internal bool IsMac { get; init; } = OperatingSystem.IsMacOS();

    /// <summary>What no Mac has, or none tells without a permission.</summary>
    private static readonly HashSet<string> _notOnMac =
    [
        "edition", "board", "boardmaker", "boardname", "boardversion", "biosdate", "secureboot", "cpuspeednow", "cpusocket", "cpubus", "cpumultiplier", "cputemp",
        "gpumemoryused", "gpuspeed", "gputemp", "gpupower", "gpufan", "gpudriver", "memorymost", "desktop",
        "bootmode", "tpm", "virtualmachine", "init", "npu", "diskspeed", "diskread", "diskwrite", "hdr", "brightness", "camera", "mouse", "keyboard", "controller", "bluetooth",
        "batterypower", "batterysize", "threads", "handles", "apppeak", "terminal", "apps", "wifisignal",
    ];

    /// <summary>What some parts are on a Mac, where the usual words are about other systems.</summary>
    private static readonly Dictionary<string, (string? Title, string About)> _onMac = new()
    {
        ["os"] = (null, "the system, which is macOS"),
        ["release"] = (null, "its version, such as 26.1"),
        ["version"] = (null, "the name of its version, such as Tahoe"),
        ["build"] = (null, "its build, such as 25B78"),
        ["arch"] = (null, "the kind of processor, such as Arm64"),
        ["installed"] = ("Set up", "when the Mac was set up"),
        ["packages"] = (null, "how many packages Homebrew has, such as 120 (Homebrew)"),
        ["bios"] = (null, "the version of its firmware"),
        ["cpuspeed"] = (null, "its usual speed, such as 3.8 GHz, on a Mac with an Intel processor"),
        ["cpufeatures"] = (null, "what it knows for faster programs, such as AES, NEON"),
        ["coretypes"] = (null, "how many of its cores are fast and how many save power, such as 8 fast, 4 saving power"),
        ["cpucache"] = (null, "its caches, such as L1 192 KB, L2 16 MB"),
        ["loadaverage"] = (null, "how many programs wanted the processor over 1, 5 and 15 minutes"),
        ["gpumemory"] = (null, "how much memory the graphics have, on a Mac where they have their own"),
        ["memorytype"] = (null, "the kind of its memory, such as LPDDR5"),
        ["memorymodules"] = (null, "how many memory modules it has, such as 2 of 4, on a Mac where they can be changed"),
        ["memorymaker"] = (null, "who made its memory"),
        ["swap"] = ("Swap", "how much of the drive is there for when memory runs out"),
        ["swapused"] = ("Swap in use", "how much of that is in use"),
        ["filesystem"] = (null, "how files are kept on the system drive, such as apfs"),
        ["disks"] = (null, "its drives by name, such as APPLE SSD AP1024Z (1.0 TB, NVMe SSD)"),
        ["screen"] = (null, "its main screen, such as 3024x1964 at 120 Hz"),
        ["monitors"] = (null, "its screens by name, such as Studio Display"),
        ["powerplan"] = ("Energy mode", "how it saves power: automatic, low power or high power"),
        ["screenreader"] = (null, "the screen reader that is running, such as VoiceOver"),
        ["contrast"] = ("Increase contrast", "on, when Increase contrast is"),
    };

    /// <summary>A format to choose, with only what this system can tell, in its words.</summary>
    private string Offered(string format) => IsMac
        ? NowPlaying.Formats.Without(format, _notOnMac).Replace("page file $swap", "swap $swap", StringComparison.Ordinal).Replace("power plan $", "energy mode $", StringComparison.Ordinal)
            .Replace("contrast theme $", "increase contrast $", StringComparison.Ordinal).Replace("installed $", "set up $", StringComparison.Ordinal)
        : format;

    private Func<string> _sizes = static () => "GB";
    private Func<string> _units = static () => "auto";
    private Func<string> _decimals = static () => "0";
    private Func<string> _times = static () => "short";
    private Func<string> _drives = static () => "system";

    public void Start(Extension applecat)
    {
        ArgumentNullException.ThrowIfNull(applecat);
        applecat.Title = "System info";
        applecat.Help = HelpText.All;
        applecat.VariableSpace = "sysinfo";
        var format = applecat.AddSetting(new ExtensionSetting("format", "What /sysinfo says", Offered(Usual))
        {
            HasVariables = true,
            Presets =
            [
                ("Usual", Offered(Usual)),
                ("Short", "[$cpu][, $memory memory][, $gpu]"),
                ("Memory and storage", "[$memoryused of $memory memory in use][, storage $storage]"),
                ("How busy it is now", Offered("[Processor $cpuload][ at $cpuspeednow][, graphics $gpuload][, memory $memoryload][, drives $diskspeed][, battery $battery][, $batterypower]")),
                ("What is connected", Offered("[Screens $monitors][, sound $audio][, microphone $microphone][, camera $camera][, mouse $mouse][, game controller $controller][, Bluetooth $bluetooth]")),
                ("Everything", Offered(Everything)),
                ("Everything, with what says something about you, such as your screen reader and private address", Offered(Everything
                    + "[, screen reader $screenreader][, contrast theme $contrast][, language $language][, online by $connection][, network adapter $networkadapter][, $bandwidth][, traffic $traffic][, by adapter $adaptertraffic][, AppleCat opened $appruns][, open for $appruntime in all][, IRC traffic $apptraffic][, $applines][, $applinerate a minute][, in all $apptrafficall][, $applinesall][, open programs $apps][, keyboard $keyboard][, Wi-Fi signal $wifisignal][, $timezone][, $localtime][, computer name $computername][, user $username][, private address $privateaddress]")),
                ("Only the system and the time since restart", "$os[ $release][, up $uptime]"),
            ],
            WhyNot = static text => string.IsNullOrWhiteSpace(text) ? "type something, such as $cpu, $memory memory" : null,
        });
        _sizes = applecat.AddSetting(new ExtensionSetting("sizes", "Sizes", "GB")
        {
            Kind = ExtensionSettingKind.Choice,
            Choices = ["GB", "GB1000", "GiB"],
            ChoiceLabels = IsMac ? ["GB and TB, counted in 1024s", "GB and TB, counted in 1000s as macOS does, and as on the box", "GiB and TiB"]
                : ["GB and TB, counted in 1024s as Windows does", "GB and TB, counted in 1000s as on the box", "GiB and TiB"],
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

        _app = applecat.App;
        _computer = ThisComputer ?? Ask() ?? _computer;
        foreach (var part in Parts().Where(p => !IsMac || !_notOnMac.Contains(p.Name)).Select(p => IsMac && _onMac.TryGetValue(p.Name, out var its) ? p with { Title = its.Title ?? p.Title, About = its.About } : p))
        {
            applecat.AddVariable(part.Name, part.About, () => (_measured.Value ?? Early)?.GetValueOrDefault(part.Name) ?? part.Read());
            _parts.Add(part);
        }

        // Keys, aliases and messages with some of them don't keep everything else waiting.
        applecat.OnVariablesWanted(async names =>
        {
            var values = await MeasureAsync(names);
            _early = new Prepared(values, TimeProvider.System.GetTimestamp());
        });
        ReadRecord(applecat.DataFolder);
        _networks = [.. _app.Networks];
        _app.Networks.CollectionChanged += NetworksChanged;
        _usage = new AppUsage(Path.Combine(applecat.DataFolder, "applecat-usage.txt"), Environment.ProcessId, AppUsage.AppStarted(), static () => DateTime.UtcNow, traffic: AppTraffic);
        applecat.AddTimer(TimeSpan.FromHours(1), () =>
        {
            KeepRecord();
            _usage.Keep();
        }, isRepeated: true);
        AddFigures(applecat);

        // Some parts take a moment to measure, and the window shouldn't wait for them.
        applecat.OfferStatus("How busy this computer is", "[Processor $cpuload][, memory $memoryload]", TimeSpan.FromSeconds(10), async fill =>
        {
            _measured.Value = [];
            return await Task.Run(fill);
        },
        [
            ("Processor and memory", "[Processor $cpuload][, memory $memoryload]"),
            ("Processor", "[Processor $cpuload]"),
            ("Memory", "[Memory $memoryload]"),
            .. IsMac ? Array.Empty<(string, string)>() : [("Drives", "[Drives $diskspeed]")],
            ("Time since restart", "[Up $uptime]"),
        ]);
        applecat.AddCommand(
            "sysinfo", "[PART…, list or settings] [-me]",
            "Tells this channel or chat about your computer, or only one part, such as cpu. list shows you every part. With -me, only you get it",
            c => RunAsync(c, applecat, format),
            (_, words) => _parts.Select(p => p.Name).Concat(words.Count == 1 ? ["list", "settings", "-me"] : ["-me"]));
    }

    /// <summary>
    /// What follows a command, without -me, and whether that was there. This decides who gets the answer,
    /// since AppleCat itself doesn't know that these commands take commas too.
    /// </summary>
    internal static (List<string> Words, bool IsOnlyMe) Read(string rest)
    {
        var all = rest.Split([' ', '\t', '\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries).ToList();
        return (all.FindAll(w => !w.Equals("-me", StringComparison.OrdinalIgnoreCase)), all.Exists(w => w.Equals("-me", StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>What was measured for the text that is told now, so that filling it in takes no time.</summary>
    private readonly AsyncLocal<Dictionary<string, string>?> _measured = new();

    /// <summary>Measures the parts that a text has on another thread, since some take a moment.</summary>
    private Task<Dictionary<string, string>> MeasureAsync(string format) =>
        MeasureAsync(System.Text.RegularExpressions.Regex.Matches(format, @"\$\{?(?:sysinfo\.)?(\w+)").Select(m => m.Groups[1].Value).ToHashSet());

    private Task<Dictionary<string, string>> MeasureAsync(IReadOnlySet<string> names) =>
        Task.Run(() => _parts.Where(p => names.Contains(p.Name)).ToDictionary(p => p.Name, Try));

    /// <summary>What was measured for a text that is about to be filled in.</summary>
    private volatile Prepared? _early;

    private sealed record Prepared(IReadOnlyDictionary<string, string> Values, long At);

    /// <summary>
    /// What was measured for a text that is filled in now. The slowest of what else it waits for has ten seconds.
    /// After that it is for another text, which would tell what was true a while ago.
    /// </summary>
    private IReadOnlyDictionary<string, string>? Early => _early is { } its && TimeProvider.System.GetElapsedTime(its.At) < TimeSpan.FromSeconds(12) ? its.Values : null;

    private async Task<bool> RunAsync(CommandCall c, Extension applecat, Func<string> format)
    {
        var (given, isOnlyMe) = Read(c.Rest);
        var words = given.ConvertAll(w => w.TrimStart('$'));
        if (words is [var only] && only.Equals("settings", StringComparison.OrdinalIgnoreCase))
        {
            applecat.OpenSettings();
            return true;
        }

        if (words is [var all] && all.Equals("list", StringComparison.OrdinalIgnoreCase))
        {
            // Some take a moment to measure, and everything else goes on meanwhile.
            var values = await Task.Run(() => _parts.Select(Try).ToList());
            foreach (var (part, value) in _parts.Zip(values))
            {
                c.Show($"{part.Name}, {part.Title}: {(value is { Length: > 0 } ? value : "unknown")}{(part.IsPrivate ? " (says something about you)" : "")}");
            }

            c.App.Announcer.Answer($"{_parts.Count} parts listed");
            return true;
        }

        if (words.Count == 0)
        {
            var text = format();
            _measured.Value = await MeasureAsync(text);

            // Once it is unloaded, its variables would only be their names.
            return !_isOver && await applecat.TellAsync(c.Conversation, text, isOnlyMe);
        }

        var parts = new List<Part>();
        foreach (var word in words)
        {
            if (_parts.Find(p => p.Name.Equals(word, StringComparison.OrdinalIgnoreCase)) is not { } part)
            {
                c.App.Announcer.Answer($"There is no part {word}. /sysinfo list has them all");
                return false;
            }

            parts.Add(part);
        }

        var told = await Task.Run(() => parts.Select(p => (p.Title, Value: Try(p))).Where(p => p.Value.Length > 0).Select(p => $"{p.Title}: {p.Value}").ToList());
        if (told.Count == 0)
        {
            c.App.Announcer.Answer("This computer doesn't tell that");
            return false;
        }

        // A $ in it is only text.
        return await applecat.TellAsync(c.Conversation, string.Join(", ", told).Replace("$", "$$", StringComparison.Ordinal), isOnlyMe);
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

    /// <summary>This computer, or null on a system that can't be asked much.</summary>
    internal static Computer? Ask() => OperatingSystem.IsWindows() ? new WindowsComputer() : OperatingSystem.IsLinux() ? new LinuxComputer("/", new Remembered(LinuxComputer.Run).Ask)
        : OperatingSystem.IsMacOS() ? new MacComputer("/", new Remembered(LinuxComputer.Run).Ask, LinuxComputer.Run) : null;

    internal Computer? ThisComputer { get; init; }

    private Computer _computer = new Unknown();

    /// <summary>A system without a part of its own here. What .NET knows is told there too.</summary>
    private sealed class Unknown : Computer
    {
        public override string System => RuntimeInformation.OSDescription;
    }

    private List<Part> Parts()
    {
        // What never changes while the computer is on is asked once, and only when it is wanted.
        var c = _computer;
        static Func<string> Once(Func<string> read) => Remembered.Once(read);
        static string Number(int number) => number > 0 ? number.ToString(CultureInfo.InvariantCulture) : "";
        static string Percent(long part, long all) => all > 0 ? $"{part * 100 / all}%" : "";
        IEnumerable<string> Whole() => c.Places().Where(p => !c.IsWithinAnother(p));
        static string Rounded(double? number, string unit) => number is { } known ? $"{Math.Round(known).ToString(CultureInfo.InvariantCulture)} {unit}" : "";
        static string Gigahertz(double speed) => speed <= 0 ? "" : speed.ToString("0.0", CultureInfo.InvariantCulture) + " GHz";
        return
        [
            new("os", "System", "the system, such as Windows or Fedora Linux", Once(() => c.System)),
            new("release", "Release", "its version, such as 11", Once(() => c.Release)),
            new("edition", "Edition", "its edition, such as Pro", Once(() => c.Edition)),
            new("version", "Version", "the name of its version, such as 25H2", Once(() => c.Version)),
            new("build", "Build", "its build, such as 26100.2314, or the kernel of Linux", Once(() => c.Build)),
            new("arch", "Processor type", "the kind of processor, such as X64", () => RuntimeInformation.OSArchitecture.ToString()),
            new("installed", "Installed", "when Windows was installed, which a large update counts as", Once(() => c.Installed?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "")),
            new("packages", "Packages", "how many packages Linux has, such as 1204 (dpkg)", c.Packages),
            new("model", "Computer", "the maker and model of the computer", Once(() => c.Model)),
            new("board", "Main board", "its main board", Once(() => c.Board)),
            new("bios", "Firmware", "the version and date of its firmware", Once(() => c.Firmware)),
            new("boardmaker", "Main board maker", "who made its main board", Once(() => Computer.Named("", c.BoardParts.Maker))),
            new("boardname", "Main board name", "the name of its main board", Once(() => Computer.Named("", c.BoardParts.Name))),
            new("boardversion", "Main board version", "the version of its main board", Once(() => Computer.Named("", c.BoardParts.Version))),
            new("biosmaker", "Firmware maker", "who made its firmware", Once(() => c.FirmwareParts.Maker)),
            new("biosversion", "Firmware version", "the version of its firmware", Once(() => c.FirmwareParts.Version)),
            new("biosdate", "Firmware date", "the date of its firmware", Once(() => c.FirmwareParts.Date)),
            new("case", "Kind of computer", "laptop, desktop or another kind", Once(() => c.Case)),
            new("secureboot", "Secure Boot", "on or off", Once(() => c.SecureBoot)),
            new("bootmode", "Starts with", "UEFI or BIOS", Once(() => c.BootMode)),
            new("tpm", "Security chip", "the version of its TPM, such as 2.0", Once(() => c.SecurityChip)),
            new("virtualmachine", "Virtual machine", "what it is a virtual machine of, such as VirtualBox or WSL", Once(() => c.VirtualMachine)),
            new("init", "Startup system", "what starts the services of Linux, such as systemd", Once(() => c.Starter)),
            new("cpu", "Processor", "the computer's processor", Once(() => c.Processor)),
            new("physicalcores", "Cores", "how many cores the processor has", Once(() => Number(c.Cores))),
            new("cores", "Threads", "how many threads the processor runs at once", () => Number(Environment.ProcessorCount)),
            new("coretypes", "Kinds of cores", "how many of its cores are fast and how many save power, such as 8 fast, 16 saving power", Once(() => c.CoreKinds is ( > 0, _) and var (fast, saving) ? $"{fast} fast, {saving} saving power" : "")),
            new("cpufeatures", "Processor features", "what it knows for faster programs, such as AVX2, AES", Once(Features)),
            new("cpuspeed", "Processor speed", "its usual speed, such as 3.8 GHz", Once(() => Gigahertz(c.Speed))),
            new("cpuspeednow", "Processor speed now", "how fast it works now, such as 4.6 GHz", () => Gigahertz(c.SpeedNow())),
            new("cpusocket", "Processor socket", "what the processor sits in, such as LGA1700", Once(() => c.Socket)),
            new("cpubus", "Bus speed", "the clock that the processor multiplies, such as 100 MHz", Once(() => c.Bus > 0 ? $"{c.Bus} MHz" : "")),
            new("cpumultiplier", "Multiplier", "how often it does so at its usual speed, such as 38", Once(() => c.Bus > 0 && c.Speed > 0 ? Number((int)Math.Round(c.Speed * 1000 / c.Bus)) : "")),
            new("cpucache", "Processor cache", "its caches, such as L1 1.4 MB, L2 24 MB, L3 36 MB", Once(() => Caches(c.Caches))),
            new("cpuload", "Processor in use", "how busy the processor is now, such as 12%", Load),
            new("cputemp", "Processor temperature", "how warm the processor is, on Linux, such as 45 °C", () => Rounded(c.Temperature(), "°C")),
            new("loadaverage", "Load average", "how many programs wanted the processor over 1, 5 and 15 minutes, on Linux", c.LoadAverage),
            new("gpu", "Graphics", "its graphics", Once(() => string.Join(" and ", c.Graphics))),
            new("gpumemory", "Graphics memory", "how much memory the graphics have", () => Size(c.GraphicsMemory)),
            new("gpumemoryused", "Graphics memory in use", "how much of it is in use", () => Size(c.GraphicsMemoryUsed())),
            new("gpuload", "Graphics in use", "how busy the graphics are now, such as 30%", () => c.GraphicsLoad() is { } load ? $"{load}%" : ""),
            new("gpuspeed", "Graphics speed now", "how fast the graphics work now, such as 1.9 GHz", () => Gigahertz(c.GraphicsSpeed())),
            new("gputemp", "Graphics temperature", "how warm the graphics are, such as 45 °C", () => Rounded(c.GraphicsTemperature(), "°C")),
            new("gpupower", "Graphics power", "how much power the graphics use now, such as 35 W", () => Rounded(c.GraphicsPower(), "W")),
            new("gpufan", "Graphics fan", "how fast the fan of the graphics turns, such as 40%", c.GraphicsFan),
            new("gpudriver", "Graphics driver", "the version of the graphics driver", Once(() => c.GraphicsDriver)),
            new("npu", "Neural processor", "what works out AI, beside the graphics", Once(() => string.Join(" and ", c.NeuralProcessors()))),
            new("memory", "Memory", "how much memory it has", () => Size(c.Memory().Total)),
            new("memoryused", "Memory in use", "how much of its memory is in use", () => c.Memory() is var (total, free) ? Size(total - free) : ""),
            new("memoryfree", "Free memory", "how much of its memory is free", () => Size(c.Memory().Free)),
            new("memoryload", "Memory in use", "how much of its memory is in use, such as 45%", () => c.Memory() is var (total, free) ? Percent(total - free, total) : ""),
            new("memorytype", "Memory type", "the kind and speed of its memory, such as DDR5, 4800 MT/s", Once(() => c.MemoryKind)),
            new("memorymodules", "Memory modules", "how many memory modules it has, such as 2 of 4", Once(() => c.MemoryModules is var (used, slots) && used > 0 ? $"{used} of {slots}" : "")),
            new("memorymaker", "Memory maker", "who made its memory, and what it is called", Once(() => c.MemoryMaker)),
            new("memorymost", "Most memory", "how much memory the main board can take", () => Size(c.MemoryMost)),
            new("swap", "Page file", "how much of a drive is there for when memory runs out", () => Size(c.Swap().Total)),
            new("swapused", "Page file in use", "how much of that is in use", () => Size(c.Swap().Used)),
            new("storage", "Storage", "free and total space on its drives", Storage),
            new("drivespace", "Space on each drive", "free and total space on each of its drives, with the names that you gave them", () => OnEach(c.Places()), IsPrivate: true),
            new("storagefree", "Free storage", "how much is free on all its drives together", () => FreeSpace(Whole().Select(c.Room))),
            new("storagetotal", "All storage", "how much all its drives hold together", () => Size(Whole().Sum(p => c.Room(p).Total))),
            new("alldrives", "All drives", "the space on each of its drives and on all together, and nothing when it has only one", AllDrives),
            new("filesystem", "File system", "how files are kept on the system drive, such as NTFS", () => c.Places() is [var first, ..] ? new DriveInfo(first).DriveFormat : ""),
            new("opticaldrives", "Disc drive", "what reads CDs and DVDs", () => string.Join(", ", c.OpticalDrives())),
            new("disks", "Drives", "its drives by name, such as Samsung SSD 990 PRO (1.8 TB, NVMe SSD)", () => string.Join(", ", c.Disks().Select(d => $"{d.Name} ({Size(d.Size)}, {d.Kind})"))),
            new("diskspeed", "Drives now", "how much the drives read and write now, such as 12.5 MB/s read, 300 KB/s written", () => Drives() is var (read, written) ? $"{Rate(read)} read, {Rate(written)} written" : ""),
            new("diskread", "Drives reading now", "how much they read now", () => Drives() is var (read, _) ? Rate(read) : ""),
            new("diskwrite", "Drives writing now", "how much they write now", () => Drives() is var (_, written) ? Rate(written) : ""),
            new("screen", "Screen", "its main screen, such as 1920x1080 at 60 Hz", () => c.Screens() is [var main, ..] ? main : ""),
            new("screens", "Screens", "all its screens", () => string.Join(", ", c.Screens())),
            new("monitors", "Monitors", "its screens by name and size, such as DELL U2723QE, 27 inch", () => string.Join(" and ", c.Monitors())),
            new("hdr", "HDR", "on or off, when a screen can show it", c.Hdr),
            new("brightness", "Brightness", "how bright the screen of a laptop is, such as 60%", () => c.Brightness() is { } level ? $"{level}%" : ""),
            new("scale", "Scale", "how large the system shows things, such as 150%", c.Scale),
            new("theme", "Theme", "dark or light", c.Theme),
            new("desktop", "Desktop", "the desktop of Linux, such as GNOME on Wayland", Once(() => c.Desktop)),
            new("audio", "Sound", "what sound comes out of", c.Audio),
            new("microphone", "Microphone", "what records sound", c.Microphone),
            new("camera", "Camera", "its cameras", () => string.Join(" and ", c.Cameras())),
            new("mouse", "Mouse", "what points on the screen", () => string.Join(" and ", c.Mice())),
            new("controller", "Game controller", "what games are played with", () => string.Join(" and ", c.Controllers())),
            new("bluetooth", "Bluetooth", "what connects it over Bluetooth", () => string.Join(" and ", c.Bluetooth())),
            new("battery", "Battery", "its battery, such as 80%, charging", () => c.Battery() is { } battery ? $"{battery.Percent}%{(battery.IsCharging ? ", charging" : battery.IsPluggedIn ? ", plugged in" : "")}" : ""),
            new("batterytime", "Battery time left", "how long the battery will last, such as 2h 5m", () => c.Battery()?.Left is { } left ? Length(left, _times()) : ""),
            new("batteryhealth", "Battery health", "how much the battery holds of what it did when it was new, such as 92%", () => c.Battery()?.Health is { } health ? $"{health}%" : ""),
            new("batterycycles", "Battery cycles", "how often the battery was charged", () => Number(c.Battery()?.Cycles ?? 0)),
            new("batterypower", "Battery power", "how much power goes in or out of the battery now, such as 12.5 W", () => c.Battery()?.Power is { } watts ? watts.ToString("0.0", CultureInfo.InvariantCulture) + " W" : ""),
            new("batterysize", "Battery size", "how much the battery holds when it is full, such as 54 Wh", () => Rounded(c.Battery()?.Holds, "Wh")),
            new("powerplan", "Power plan", "how it saves power, such as Balanced", c.PowerPlan),
            new("uptime", "Up", "how long the computer has been on", () => Length(_computer.Up(), _times())),
            new("started", "On since", "when the computer was started", () => Started(DateTimeOffset.UtcNow, _computer.Up(), TimeZoneInfo.Local).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
            new("uptimerecord", "Longest up", "the longest that the computer was on, since System info was installed", () => Length(Record(), _times())),
            new("processes", "Processes", "how many programs and services are running", () => Number(System.Diagnostics.Process.GetProcesses().Length)),
            new("threads", "Threads of all programs", "how many threads they have together", () => Number(c.Running().Threads)),
            new("handles", "Open handles", "how many files and the like they have open", () => Number(c.Running().Handles)),
            new("dotnet", ".NET", "the version of .NET that AppleCat runs on", () => Environment.Version.ToString()),
            new("appmemory", "AppleCat's memory", "how much memory AppleCat uses", () => $"{c.OwnMemory() >> 20} MB"),
            new("apppeak", "AppleCat's most memory", "the most memory that AppleCat used since it was opened", () => $"{Math.Max(c.MostOwnMemory(), c.OwnMemory()) >> 20} MB"),
            new("appcpu", "AppleCat's processor time", "how long AppleCat kept the processor busy since it was opened", () => LengthOrSeconds(Environment.CpuUsage.TotalTime, _times())),
            new("appversion", "AppleCat's version", "the version of AppleCat", () => ChatApp.Version),
            new("terminal", "Terminal", "what AppleCat runs in, when it is the version for a terminal", Terminal),
            new("appuptime", "AppleCat open for", "how long AppleCat has been open", () => _usage is { } usage ? LengthOrSeconds(usage.Now, _times()) : ""),
            new("appruns", "AppleCat opened", "how often AppleCat was opened, since System info was installed", () => _usage is { } usage ? Phrases.Count(usage.Runs, "time") : "", IsPrivate: true),
            new("appruntime", "AppleCat open in all", "how long AppleCat was open in all, since System info was installed", () => _usage is { } usage ? Length(usage.All, _times()) : "", IsPrivate: true),
            new("apptraffic", "AppleCat's traffic", "how much IRC received and sent since AppleCat was opened", () => Written(AppTraffic()), IsPrivate: true),
            new("applines", "AppleCat's lines", "how many lines IRC received and sent since AppleCat was opened", () => WrittenLines(AppTraffic()), IsPrivate: true),
            new("applinerate", "AppleCat's lines a minute", "how many lines IRC received in a minute, on average since AppleCat was opened", LineRate, IsPrivate: true),
            new("apptrafficall", "AppleCat's traffic in all", "how much IRC received and sent every time that AppleCat was open, since System info counts it", () => Written(AllTraffic()), IsPrivate: true),
            new("applinesall", "AppleCat's lines in all", "the same in lines", () => WrittenLines(AllTraffic()), IsPrivate: true),
            new("apps", "Open programs", "the programs that have a window, such as Firefox and Notepad", () => string.Join(", ", c.OpenPrograms()), IsPrivate: true),
            new("screenreader", "Screen reader", "the screen reader that is running, such as NVDA or Orca", ScreenReader, IsPrivate: true),
            new("contrast", "Contrast theme", "on, when a contrast theme is", c.Contrast, IsPrivate: true),
            new("language", "Language", "the language of the system, such as English (United States)", () => CultureInfo.InstalledUICulture.EnglishName, IsPrivate: true),
            new("connection", "Connection", "how it is online, such as Wi-Fi, 866 Mbps", Connection, IsPrivate: true),
            new("networkadapter", "Network adapter", "what connects it to the network", () => string.Join(" and ", Online().Select(n => n.Description).Distinct()), IsPrivate: true),
            new("wifisignal", "Wi-Fi signal", "how well Wi-Fi is received, on Linux, such as 80%", () => c.WirelessSignal() is { } signal ? $"{signal}%" : "", IsPrivate: true),
            new("bandwidth", "Traffic now", "how fast it receives and sends now, such as 1.2 MB/s down, 80 KB/s up", () => Flow() is var (down, up) ? $"{Rate(down)} down, {Rate(up)} up" : "", IsPrivate: true),
            new("download", "Receiving now", "how fast it receives now", () => Flow() is var (down, _) ? Rate(down) : "", IsPrivate: true),
            new("upload", "Sending now", "how fast it sends now", () => Flow() is var (_, up) ? Rate(up) : "", IsPrivate: true),
            new("received", "Received", "how much was received since the computer was started, over what connects it now", () => Size(Moved().Received, 1), IsPrivate: true),
            new("sent", "Sent", "how much was sent since the computer was started, over what connects it now", () => Size(Moved().Sent, 1), IsPrivate: true),
            new("traffic", "Traffic", "what was received and sent since the computer was started, over what connects it now", Traffic, IsPrivate: true),
            new("adaptertraffic", "Traffic by adapter", "the same for each of Ethernet, Wi-Fi and the like", AdapterTraffic, IsPrivate: true),
            new("keyboard", "Keyboard", "what you type on", () => string.Join(" and ", c.Keyboards()), IsPrivate: true),
            new("timezone", "Time zone", "how far your time is from UTC, such as UTC-06:00", () => DateTimeOffset.Now.Offset is var from ? $"UTC{(from < TimeSpan.Zero ? "-" : "+")}{from:hh\\:mm}" : "", IsPrivate: true),
            new("localtime", "Your time", "the time where you are", () => DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture), IsPrivate: true),
            new("computername", "Computer name", "the name that the computer was given", () => Environment.MachineName, IsPrivate: true),
            new("username", "User name", "the name of your account on the computer", () => Environment.UserName, IsPrivate: true),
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

    internal static DateTime Started(DateTimeOffset now, TimeSpan up, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(now - up, zone).DateTime;

    internal static string LengthOrSeconds(TimeSpan time, string style) => time >= TimeSpan.FromMinutes(1) ? Length(time, style)
        : style == "words" ? Phrases.Count((int)time.TotalSeconds, "second") : Length(time, "long");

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

    private string Load()
    {
        if (_computer.Work() is not { } before)
        {
            return "";
        }

        // A moment is needed to see how much of it the processor works.
        Thread.Sleep(150);
        return _computer.Work() is { } now && now.All > before.All ? $"{Math.Clamp((now.Busy - before.Busy) * 100 / (now.All - before.All), 0, 100)}%" : "";
    }

    private string Storage()
    {
        var places = _computer.Places();
        if (_drives() != "all" || places.Count < 2)
        {
            return places.Count > 0 ? Space(places[0]) : "";
        }

        return OnEach(places);
    }

    /// <summary>With one drive this would only say again what its storage is.</summary>
    private string AllDrives()
    {
        var places = _computer.Places();
        var rooms = places.Where(p => !_computer.IsWithinAnother(p)).Select(_computer.Room).Where(r => r.Total > 0).ToList();
        return rooms.Count < 2 ? "" : $"by drive {OnEach(places, isNamed: false)}, {FreeSpace(rooms)} free of {Size(rooms.Sum(r => r.Total))} on all drives";
    }

    /// <param name="places">Where the drives are.</param>
    /// <param name="isNamed">Whether to tell what the user called them, which can be a name of someone.</param>
    private string OnEach(IReadOnlyList<string> places, bool isNamed = true) =>
        string.Join(", ", places.Select(p => (Name: isNamed || !IsNamedByUser(p) ? _computer.PlaceName(p) : "another drive", Space: Space(p))).Where(p => p.Space.Length > 0).Select(p => $"{p.Name} {p.Space}"));

    private bool IsNamedByUser(string place) => _computer.PlaceName(place) is not ("/" or "/home" or "/boot" or [_, ':']);

    private string FreeSpace(IEnumerable<(long Free, long Total)> rooms)
    {
        var known = rooms.Where(r => r.Total > 0).ToList();
        return known.Count == 0 ? "" : Free(known.Sum(r => r.Free));
    }

    private string Free(long bytes) => bytes == 0 ? "0 MB" : Size(bytes);

    private string Space(string place) => _computer.Room(place) is { Total: > 0 } room ? $"{Free(room.Free)} free of {Size(room.Total)}" : "";

    /// <summary>Caches are too small for the units of everything else.</summary>
    internal static string Caches((long First, long Second, long Third) sizes) => string.Join(", ", new[] { ("L1", sizes.First), ("L2", sizes.Second), ("L3", sizes.Third) }
        .Where(c => c.Item2 > 0).Select(c => c.Item1 + " " + (c.Item2 >= 1 << 20 ? (c.Item2 / 1048576.0).ToString("0.#", CultureInfo.InvariantCulture) + " MB" : $"{c.Item2 >> 10} KB")));

    // ---- The longest that the computer was on.

    private string _recordFile = "";
    private long _record;

    private TimeSpan Record() => TimeSpan.FromMilliseconds(Math.Max(_record, (long)_computer.Up().TotalMilliseconds));

    private void ReadRecord(string folder)
    {
        _recordFile = Path.Combine(folder, "longest-uptime.txt");
        try
        {
            _ = long.TryParse(File.Exists(_recordFile) ? File.ReadAllText(_recordFile) : "", CultureInfo.InvariantCulture, out _record);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // It starts again.
        }
    }

    internal static void WriteRecord(string file, long up, Action<string, string> write)
    {
        var next = file + "." + Path.GetRandomFileName();
        try
        {
            write(next, up.ToString(CultureInfo.InvariantCulture));
            File.Move(next, file, overwrite: true);
        }
        finally
        {
            File.Delete(next);
        }
    }

    private void KeepRecord()
    {
        var up = (long)_computer.Up().TotalMilliseconds;
        if (up <= _record)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_recordFile)!);
            WriteRecord(_recordFile, up, File.WriteAllText);
            _record = up;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // There is another time in an hour.
        }
    }

    private bool _isOver;

    public void Dispose()
    {
        _isOver = true;
        if (_recordFile.Length > 0)
        {
            KeepRecord();
        }

        if (_app is not null)
        {
            _app.Networks.CollectionChanged -= NetworksChanged;
        }

        _usage?.Keep();
        (_computer as IDisposable)?.Dispose();
    }

    private static string ScreenReader()
    {
        var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["nvda"] = "NVDA",
            ["jfw"] = "JAWS",
            ["Narrator"] = "Narrator",
            ["ZoomText"] = "ZoomText",
            ["orca"] = "Orca",
            ["cthulhu"] = "Cthulhu",
            ["fenrir"] = "Fenrir",
            ["brltty"] = "BRLTTY",
            ["VoiceOver"] = "VoiceOver",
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

    /// <summary>What the processor can do that newer programs ask for.</summary>
    private static string Features() => string.Join(", ", new[]
    {
        (System.Runtime.Intrinsics.X86.Sse42.IsSupported, "SSE4.2"), (System.Runtime.Intrinsics.X86.Avx.IsSupported, "AVX"), (System.Runtime.Intrinsics.X86.Avx2.IsSupported, "AVX2"),
        (System.Runtime.Intrinsics.X86.Avx512F.IsSupported, "AVX-512"), (System.Runtime.Intrinsics.X86.Aes.IsSupported || System.Runtime.Intrinsics.Arm.Aes.IsSupported, "AES"),
        (System.Runtime.Intrinsics.Arm.AdvSimd.IsSupported, "NEON"),
    }.Where(f => f.Item1).Select(f => f.Item2));

    /// <summary>What a terminal says about itself. A window that was started from one has that too, but isn't in it.</summary>
    private string Terminal()
    {
        if (_app?.Kind != ClientKind.Cli)
        {
            return "";
        }

        static string Set(string name) => Environment.GetEnvironmentVariable(name) ?? "";
        return Set("TERM_PROGRAM") is { Length: > 0 } program ? $"{program} {Set("TERM_PROGRAM_VERSION")}".Trim() : Set("WT_SESSION").Length > 0 ? "Windows Terminal" : Set("STY").Length > 0 ? "screen" : Set("TERM");
    }

    // ---- The network.

    private static IEnumerable<NetworkInterface> Online() => NetworkInterface.GetAllNetworkInterfaces().Where(n =>
        n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.GetIPProperties().GatewayAddresses.Count > 0);

    private string Kind(NetworkInterface n) => _computer.IsWireless(n.Name) ? "Wi-Fi" : n.NetworkInterfaceType switch
    {
        NetworkInterfaceType.Wireless80211 => "Wi-Fi",
        NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2 => "mobile network",
        NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet => "Ethernet",
        NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp => "VPN",
        _ => "network",
    };

    private string Connection() => string.Join(" and ", Online().Select(n =>
    {
        var kind = Kind(n);
        return n.Speed is <= 0 or long.MaxValue ? kind : kind + ", " + (n.Speed >= 1_000_000_000
            ? (n.Speed / 1e9).ToString("0.#", CultureInfo.InvariantCulture) + " Gbps" : (n.Speed / 1_000_000).ToString(CultureInfo.InvariantCulture) + " Mbps");
    }).Distinct());

    private static (long Received, long Sent) Moved()
    {
        var all = Online().Select(n => n.GetIPStatistics()).ToList();
        return (all.Sum(s => s.BytesReceived), all.Sum(s => s.BytesSent));
    }

    private string Traffic() => Moved() is ( > 0, _) and var (received, sent) ? $"{Size(received, 1)} received, {Size(sent, 1)} sent" : "";

    private readonly Lock _measuring = new();
    private (double Down, double Up)? _flow;
    private long _measuredAt;

    /// <summary>Bytes a second, over a moment. Both ways are measured at once, and again only after two seconds.</summary>
    private (double Down, double Up)? Flow()
    {
        lock (_measuring)
        {
            if (_measuredAt == 0 || TimeProvider.System.GetElapsedTime(_measuredAt) > TimeSpan.FromSeconds(2))
            {
                var (before, from) = (Moved(), TimeProvider.System.GetTimestamp());
                Thread.Sleep(250);
                var (after, time) = (Moved(), TimeProvider.System.GetElapsedTime(from).TotalSeconds);
                _flow = before.Received == 0 ? null : (Math.Max(0, after.Received - before.Received) / time, Math.Max(0, after.Sent - before.Sent) / time);
                _measuredAt = TimeProvider.System.GetTimestamp();
            }

            return _flow;
        }
    }

    private readonly Lock _measuringDrives = new();
    private (double Read, double Written)? _drivesNow;
    private long _drivesAt;

    /// <summary>The same for the drives.</summary>
    private (double Read, double Written)? Drives()
    {
        lock (_measuringDrives)
        {
            if (_drivesAt == 0 || TimeProvider.System.GetElapsedTime(_drivesAt) > TimeSpan.FromSeconds(2))
            {
                _drivesNow = _computer.DriveSpeed();
                _drivesAt = TimeProvider.System.GetTimestamp();
            }

            return _drivesNow;
        }
    }

    internal static string Rate(double bytes) => bytes >= 1_000_000 ? (bytes / 1e6).ToString("0.0", CultureInfo.InvariantCulture) + " MB/s" : $"{Math.Round(bytes / 1000)} KB/s";

    private static IEnumerable<string> Addresses() => Online().SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address)
        .Where(IsPrivate).Select(a => a.ToString()).Distinct();

    /// <summary>One that only means something in a home or office. A computer can also have its public one by itself.</summary>
    internal static bool IsPrivate(System.Net.IPAddress address) => address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
        && address.GetAddressBytes() is [10, ..] or [172, >= 16 and <= 31, ..] or [192, 168, ..] or [100, >= 64 and <= 127, ..] or [169, 254, ..];
}
