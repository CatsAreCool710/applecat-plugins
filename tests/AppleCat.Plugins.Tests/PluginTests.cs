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

extern alias media;

using System.Reflection;
using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Core.Tests;
using AppleCat.Irc;
using Microsoft.Extensions.Time.Testing;
using NowPlaying;
using SystemInfo;

namespace AppleCat.Plugins.Tests;

public sealed class PluginTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-test-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void The_computer_can_have_started_before_the_clocks_changed()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        var now = new DateTimeOffset(2026, 11, 1, 7, 30, 0, TimeSpan.Zero);
        Assert.Equal(new DateTime(2026, 11, 1, 1, 30, 0), SystemInfoPlugin.Started(now, TimeSpan.FromHours(2), zone));
    }

    /// <summary>An alias or script took the name before the plugin was loaded.</summary>
    internal static async Task OtherCommand(TestApp t, bool script, string name)
    {
        if (script)
        {
            var source = $"applecat.command('{name}', () => 'Other command');";
            Assert.Null(t.App.Extensions.Save("other", source) ?? t.App.Extensions.Load("other", isPlugin: false));
        }
        else
        {
            Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, $"/alias {name} /say Other command"));
        }
    }

    internal static void Choose(TestApp t, Conversation where, string name)
    {
        var target = new ActionTarget(where);
        t.App.Extensions.ActionsFor(ActionPlace.Extras, target).Single(a => a.Name == name).RunOn!(target);
    }

    /// <summary>Packs a plugin, installs it and loads it. Those that are given out can be tried by naming their folder.</summary>
    private Extension Install(TestApp t, Type plugin) => Install(t, plugin, _folder);

    internal static Extension Install(TestApp t, Type plugin, string folder)
    {
        var name = plugin.Assembly.GetName().Name!;
        var packages = Environment.GetEnvironmentVariable("APPLECAT_PACKAGES");
        var source = typeof(PluginTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(m => m.Key == "Plugins").Value!;
        var from = Path.Combine(folder, "from", name);
        Directory.CreateDirectory(from);
        File.Copy(plugin.Assembly.Location, Path.Combine(from, name + ".dll"));
        File.Copy(Path.Combine(source, name, ExtensionInfo.FileName), Path.Combine(from, ExtensionInfo.FileName));
        var file = Path.Combine(folder, name + ExtensionPackage.Ending);
        ExtensionPackage.OfPlugin(from).Save(file);
        var package = ExtensionPackage.Open(packages is null ? file : Path.Combine(packages, name + ExtensionPackage.Ending));
        Assert.Null(t.App.Extensions.Install(package, loads: true));
        Assert.True(package.Info is { Version.Length: > 0, About.Length: > 0, Author.Length: > 0 });
        Assert.Contains(package.Info.License, new[] { "GPL-3.0-or-later", "GPL-3.0-only", "GPL-2.0-or-later", "LGPL-3.0-or-later", "LGPL-2.1-or-later", "AGPL-3.0-or-later", "MIT", "ISC", "0BSD", "BSD-2-Clause", "BSD-3-Clause", "Apache-2.0", "MPL-2.0", "Unlicense", "CC0-1.0" });

        // People read what is new before they update.
        Assert.Equal(package.Info.Version, package.Info.Changes[0].Version);
        return t.App.Extensions.Find(name)!;
    }

    private static Task<bool> Type(TestApp t, string text) => Commands.TypedAsync(t.App, t.Network.Server, text);

    /// <summary>The players of whoever runs this are never asked nor told anything.</summary>
    [Fact]
    public void Media_control_adds_its_command_and_actions() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        var it = Apart.Start(t, new media::MediaControl.MediaControlPlugin { Find = static () => Task.FromResult<IReadOnlyList<media::MediaControl.IPlayer>>([]) });
        Assert.False(await Type(t, "/media next"));
        Assert.Equal("! No player is open", t.Listener.Said[^1]);
        Assert.True(await Type(t, "/set standin.player No such player"));
        Assert.False(await Type(t, "/media next"));
        Assert.Contains("No such player isn't open", t.Listener.Said[^1], StringComparison.Ordinal);
        Assert.False(await Type(t, "/set standin.step 0"));
        Assert.True(await Type(t, "/media use auto"));
        Assert.Equal("! Whichever player plays is controlled", t.Listener.Said[^1]);
        Assert.Equal(5, it.OwnSettings.Count);
        Assert.Contains("prev", CommandCompletion.After(t.Network.Server, ["media"], "p")!);
    });

    private sealed class ChangingComputer : Computer
    {
        public override string System => "Here";

        public int Calls { get; private set; }

        public override (long Total, long Free) Memory() => (100, ++Calls * 10);
    }

    [Fact]
    public void A_measurement_is_kept_until_the_next_request_for_variables() => OneThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var t = new TestApp(clock: clock, folder: Path.Combine(_folder, "data"));
        var computer = new ChangingComputer();
        using var plugin = new SystemInfoPlugin { ThisComputer = computer };
        Apart.Start(t, plugin);
        for (var i = 1; i <= 2; i++)
        {
            const string Text = "$sysinfo.memoryload";
            await t.App.Extensions.PrepareAsync(Text);
            clock.Advance(TimeSpan.FromSeconds(5));
            Assert.Equal($"{100 - 10 * i}%", Variables.Fill(Text, t.Network));
            Assert.Equal(i, computer.Calls);
        }
    });

    [Fact]
    public void System_info_fills_in_the_format() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        var it = Install(t, typeof(SystemInfoPlugin));
        Assert.True(await Type(t, "/sysinfo -me"));
        var said = t.Listener.Said[^1];
        Assert.Contains(OperatingSystem.IsWindows() ? "Windows" : Variables.Fill("$sysinfo.os", t.App.Networks[0]), said, StringComparison.Ordinal);
        Assert.DoesNotContain("(,", said, StringComparison.Ordinal);
        Assert.Contains($"{Environment.ProcessorCount} threads", said, StringComparison.Ordinal);
        Assert.DoesNotContain("$", said, StringComparison.Ordinal);
        Assert.DoesNotContain(", ,", said, StringComparison.Ordinal);

        Assert.True(await Type(t, "/set SystemInfo.format /me has $memory[ and $nothing][, $cores]"));
        Assert.True(await Type(t, "/set SystemInfo.sizes GiB"));
        Assert.True(await Type(t, "/set SystemInfo.decimals 1"));
        Assert.True(await Type(t, "/sysinfo -me"));
        Assert.Matches($@"me has \d+\.\d GiB\[ and \$nothing\], {Environment.ProcessorCount}$", t.Listener.Said[^1]);
        Assert.False(await Type(t, "/set SystemInfo.decimals 3"));
        Assert.NotNull(it.WhyNot(it.OwnSettings[0], " "));
        Assert.All(it.OwnSettings, s => Assert.Null(it.WhyNot(s, s.Usual)));

        // One part by its name, all of them only for the user, and none that isn't there.
        Assert.True(await Type(t, "/sysinfo cores memoryload -me"));
        Assert.Matches($@"Threads: {Environment.ProcessorCount}, Memory in use: \d+%$", t.Listener.Said[^1]);
        Assert.True(await Type(t, "/sysinfo list"));
        Assert.EndsWith("parts listed", t.Listener.Said[^1], StringComparison.Ordinal);
        var listed = t.Network.Server.Lines.Where(l => l.Text.StartsWith("computername, ", StringComparison.Ordinal)).ToList();
        Assert.EndsWith("(says something about you)", Assert.Single(listed).Text, StringComparison.Ordinal);
        Assert.False(await Type(t, "/sysinfo nothing"));
        Assert.Contains("cpuload", Completion.Start(t.Network.Server, "/sysinfo cpu", 12)!.Choices);
        Assert.True(it.OwnSettings[0].HasVariables);
        Assert.DoesNotContain("$", Variables.Fill((OperatingSystem.IsMacOS() ? "" : "$sysinfo.edition ") + "$sysinfo.version $sysinfo.build $sysinfo.cpuspeed $sysinfo.cpuload $sysinfo.gpumemory $sysinfo.screens $sysinfo.scale $sysinfo.theme $sysinfo.audio $sysinfo.connection $sysinfo.traffic $sysinfo.started $sysinfo.processes", t.Network), StringComparison.Ordinal);
        foreach (var name in new[] { "memoryused", "memoryfree", "storage", "uptime", "screen" })
        {
            Assert.NotEqual("$sysinfo." + name, Variables.Fill("$sysinfo." + name, t.Network));
        }
    });

    [Theory]
    [InlineData(0, 0, 0, 5, "0m", "5s", "0 minutes")]
    [InlineData(0, 0, 7, 5, "7m", "7m 5s", "7 minutes")]
    [InlineData(0, 1, 0, 5, "1h 0m", "1h 0m 5s", "1 hour")]
    [InlineData(2, 3, 4, 5, "2d 3h", "2d 3h 4m 5s", "2 days and 3 hours")]
    public void Time_since_restart_is_written_as_wanted(int days, int hours, int minutes, int seconds, string brief, string full, string words)
    {
        var time = new TimeSpan(days, hours, minutes, seconds);
        Assert.Equal((brief, full, words),
            (SystemInfoPlugin.Length(time, "short"), SystemInfoPlugin.Length(time, "long"), SystemInfoPlugin.Length(time, "words")));

        // How long AppleCat is open is told in seconds at first.
        Assert.Equal(time.TotalMinutes < 1 ? ("5s", "5 seconds") : (brief, words), (SystemInfoPlugin.LengthOrSeconds(time, "short"), SystemInfoPlugin.LengthOrSeconds(time, "words")));
    }

    [Fact]
    public void Sizes_are_written_as_wanted()
    {
        const long Bytes = 32L << 30;
        Assert.Equal(("32 GB", "34.4 GB", "32.00 GiB", ""),
            (SystemInfoPlugin.Size(Bytes, "GB", 0), SystemInfoPlugin.Size(Bytes, "GB1000", 1), SystemInfoPlugin.Size(Bytes, "GiB", 2), SystemInfoPlugin.Size(0, "GB", 0)));

        // Large ones in TB, always with a decimal place, and small ones in MB.
        const long Drive = 2_000_398_934_016;
        Assert.Equal(("1.8 TB", "2.0 TB", "1.82 TiB", "1863 GB", "512 MB", "0.5 GB", "0.03 TB"),
            (SystemInfoPlugin.Size(Drive, "GB", 0), SystemInfoPlugin.Size(Drive, "GB1000", 0), SystemInfoPlugin.Size(Drive, "GiB", 2), SystemInfoPlugin.Size(Drive, "GB", 0, "G"),
                SystemInfoPlugin.Size(512L << 20, "GB", 0), SystemInfoPlugin.Size(512L << 20, "GB", 1, "G"), SystemInfoPlugin.Size(Bytes, "GB", 2, "T")));
    }

    /// <summary>Puts files in a folder that stands for the whole of a Linux computer.</summary>
    private LinuxComputer Linux(params (string File, string Text)[] files)
    {
        foreach (var (file, text) in files)
        {
            var path = Path.Combine(_folder, "root", file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        return new(Path.Combine(_folder, "root"), (command, words) => $"{command} {string.Join(' ', words)}" switch
        {
            "gsettings get org.gnome.desktop.interface color-scheme" => "'prefer-dark'\n",
            "gsettings get org.gnome.desktop.a11y.interface high-contrast" => "true\n",
            "pactl get-default-sink" => "two\n",
            "pactl list sinks" => "Sink #1\n\tName: one\n\tDescription: Speakers\nSink #2\n\tName: two\n\tDescription: Headphones\n",
            _ => "",
        });
    }

    private sealed class Drives(bool known) : Computer
    {
        public override string System => "Test";

        public override IReadOnlyList<string> Places() => ["A:", "B:"];

        public override (long Free, long Total) Room(string place) => (0, known ? 500L << 30 : 0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_full_drive_is_different_from_an_unknown_one(bool known) => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        using var plugin = new SystemInfoPlugin { ThisComputer = new Drives(known) };
        Apart.Start(t, plugin);
        var free = Variables.Fill("$sysinfo.storagefree", t.Network);
        Assert.Equal(known ? "0 MB" : "", free);
        foreach (var name in new[] { "storage", "drivespace", "alldrives" })
        {
            var answer = Variables.Fill("$sysinfo." + name, t.Network);
            if (known)
            {
                Assert.Contains("0 MB free of 500 GB", answer, StringComparison.Ordinal);
            }
            else
            {
                Assert.Empty(answer);
            }
        }
    });

    [Theory]
    [InlineData("base_frequency", 3600000, 3.6)]
    [InlineData("bios_limit", 3200000, 0)]
    [InlineData("cpuinfo_max_freq", 4900000, 0)]
    public void The_top_speed_is_not_the_usual_speed(string name, int speed, double expected)
    {
        using var computer = Linux(("sys/devices/system/cpu/cpu0/cpufreq/" + name, speed.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("proc/cpuinfo", "cpu MHz : 4800"));
        Assert.Equal(expected, computer.Speed);
    }

    [Fact]
    public void The_usual_speed_can_come_from_the_processor()
    {
        using var computer = Linux(("sys/devices/system/cpu/cpu0/acpi_cppc/nominal_freq", "3200"),
            ("sys/devices/system/cpu/cpu0/cpufreq/cpuinfo_max_freq", "4900000"));
        Assert.Equal(3.2, computer.Speed);
    }

    [Fact]
    public void A_processor_can_have_its_name_and_cores_outside_cpuinfo()
    {
        using var computer = Linux(("proc/cpuinfo", "processor : 0\nCPU architecture : 8\n"),
            ("proc/device-tree/model", "Small board\0"),
            ("sys/devices/system/cpu/cpu0/topology/core_id", "1"), ("sys/devices/system/cpu/cpu0/topology/physical_package_id", "0"),
            ("sys/devices/system/cpu/cpu1/topology/core_id", "1"), ("sys/devices/system/cpu/cpu1/topology/physical_package_id", "0"),
            ("sys/devices/system/cpu/cpu2/topology/core_id", "1"), ("sys/devices/system/cpu/cpu2/topology/physical_package_id", "1"));
        Assert.Equal(("Small board", 2), (computer.Processor, computer.Cores));
    }

    [Theory]
    [InlineData("Server", "Windows Server 2022 Standard", 20348, "Server 2022")]
    [InlineData("Server Core", "Windows Server 2025 Datacenter", 26100, "Server 2025")]
    [InlineData("Client", "Windows 10 Pro", 22621, "11")]
    [InlineData("Client", "Windows 10 Pro", 19045, "10")]
    public void Windows_server_is_named_as_a_server(string type, string product, int build, string release)
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(release, WindowsComputer.ReleaseOf(new Version(10, 0, build), type, product));
        }
    }

    [Fact]
    public void A_removed_network_keeps_its_share_of_the_traffic() => OneThread.Run(async () =>
    {
        using var first = new ScriptedServer();
        using var second = new ScriptedServer();
        var other = second.Config();
        other.Name = "Other";
        await using var t = new TestApp(settings: new Settings { Networks = [first.Config(), other] }, folder: Path.Combine(_folder, "data")) { Server = first };
        using var plugin = new SystemInfoPlugin { ThisComputer = new ChangingComputer() };
        Apart.Start(t, plugin);
        var network = t.App.Networks[1];
        var connecting = Task.WhenAll(t.Network.ConnectAsync(), network.ConnectAsync());
        try
        {
            await Task.WhenAll(first.Accept(), second.Accept());
            await connecting;
            await t.Until(() => t.Network.IsConnected && network.IsConnected, "both networks");

            // Each still says a line or two of its own after that, which would count in between.
            var (last, since) = (-1L, TimeProvider.System.GetTimestamp());
            await t.Until(
                () =>
                {
                    var now = t.Network.Moved.LinesSent + network.Moved.LinesSent;
                    if (now != last)
                    {
                        (last, since) = (now, TimeProvider.System.GetTimestamp());
                    }

                    return TimeProvider.System.GetElapsedTime(since) > TimeSpan.FromMilliseconds(400);
                },
                "the first lines to be sent");
            const string Text = "$sysinfo.applines $sysinfo.apptraffic $sysinfo.applinesall $sysinfo.apptrafficall";
            var before = Variables.Fill(Text, t.Network);
            Assert.Contains("received", before, StringComparison.Ordinal);
            t.App.Networks.Move(1, 0);
            t.App.Networks.Move(0, 1);
            Assert.Equal(before, Variables.Fill(Text, t.Network));
            t.App.Networks.Remove(network);
            try
            {
                Assert.Equal(before, Variables.Fill(Text, t.Network));
                var lines = t.Network.Moved.LinesReceived + network.Moved.LinesReceived;
                await first.Send(":s NOTICE me :one more");
                await t.Until(() => t.Network.Moved.LinesReceived + network.Moved.LinesReceived > lines, "another line");
                Assert.StartsWith($"{lines + 1} lines received", Variables.Fill("$sysinfo.applinesall", t.Network), StringComparison.Ordinal);
            }
            finally
            {
                t.App.Networks.Add(network);
            }
        }
        finally
        {
            second.Hang();
        }
    });

    [Fact]
    public void The_description_of_installing_is_for_the_Mac() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        using var plugin = new SystemInfoPlugin { IsMac = true, ThisComputer = new ChangingComputer() };
        var added = Apart.Start(t, plugin);
        Assert.Equal("when the Mac was set up", added.Variables.Single(v => v.Name == "installed").About);
    });

    [Fact]
    public void An_interrupted_record_keeps_the_previous_one()
    {
        var file = Path.Combine(_folder, "longest-uptime.txt");
        File.WriteAllText(file, "7");
        Assert.Throws<IOException>(() => SystemInfoPlugin.WriteRecord(file, 11, (path, text) =>
        {
            File.WriteAllText(path, text[..1]);
            throw new IOException("Full");
        }));
        Assert.Equal("7", File.ReadAllText(file));
        Assert.Single(Directory.GetFiles(_folder));
        SystemInfoPlugin.WriteRecord(file, 11, File.WriteAllText);
        Assert.Equal("11", File.ReadAllText(file));
    }

    private sealed class OtherCard(long size) : INvidia
    {
        public (long Total, long Used) Memory => (size, 3L << 30);
        public double? Temperature => 48;
        public double? Speed => 1.8;
        public double? Power => 27;
        public int? Load => 22;
        public int? Fan => 45;
        public string Name => "NVIDIA Big";
        public void Dispose() { }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(12)]
    public void All_the_figures_come_from_the_same_graphics_card(int other)
    {
        const string Small = "sys/class/drm/card0/device/";
        const string Big = "sys/class/drm/card1/device/";
        using var files = Linux((Small + "uevent", "DRIVER=radeon\nPCI_ID=1002:1001"),
            (Small + "mem_info_vram_total", "536870912"), (Small + "mem_info_vram_used", "64"), (Small + "gpu_busy_percent", "99"),
            (Small + "hwmon/hwmon0/name", "radeon"), (Small + "hwmon/hwmon0/temp1_input", "81000"),
            ("sys/class/hwmon/hwmon0/name", "radeon"), ("sys/class/hwmon/hwmon0/temp1_input", "81000"),
            (Big + "uevent", "DRIVER=amdgpu\nPCI_ID=1002:1002"), (Big + "mem_info_vram_total", "8589934592"),
            (Big + "mem_info_vram_used", "0"), (Big + "gpu_busy_percent", "7"), (Big + "hwmon/hwmon1/name", "amdgpu"),
            (Big + "hwmon/hwmon1/temp1_input", "53000"), (Big + "hwmon/hwmon1/power1_input", "35000000"),
            (Big + "hwmon/hwmon1/freq1_input", "1900000000"), ("usr/share/hwdata/pci.ids", "1002  AMD\n\t1001  Small\n\t1002  Large\n"));
        using var c = new LinuxComputer(Path.Combine(_folder, "root"), (_, _) => "", other > 0 ? new OtherCard((long)other << 30) : null);
        if (other > 8)
        {
            Assert.Equal(["NVIDIA Big"], c.Graphics);
            Assert.Equal((12L << 30, 3L << 30, 22, "nvidia"), (c.GraphicsMemory, c.GraphicsMemoryUsed(), c.GraphicsLoad(), c.GraphicsDriver));
            Assert.Equal((48.0, 27.0, "45%", 1.8), (c.GraphicsTemperature(), c.GraphicsPower(), c.GraphicsFan(), c.GraphicsSpeed()));
        }
        else
        {
            Assert.Equal(["AMD Large"], c.Graphics);
            Assert.Equal((8L << 30, 0L, 7, "amdgpu"), (c.GraphicsMemory, c.GraphicsMemoryUsed(), c.GraphicsLoad(), c.GraphicsDriver));
            Assert.Equal((53.0, 35.0, "", 1.9), (c.GraphicsTemperature(), c.GraphicsPower(), c.GraphicsFan(), c.GraphicsSpeed()));
        }
    }

    [Fact]
    public void The_largest_Nvidia_card_can_come_after_an_unavailable_one()
    {
        Assert.Equal((nint)3, Nvidia.Largest(4, i => i == 1 ? 0 : (nint)i + 1, id => id == 3 ? 12UL : 4UL));
    }

    [Theory]
    [InlineData("amdgpu", "", "amdgpu")]
    [InlineData("nvidia", "NVIDIA Test", "nvidia 600")]
    public void A_card_without_a_number_only_gets_its_own_name(string driver, string name, string version)
    {
        using var computer = Linux(("sys/class/drm/card0/device/uevent", "DRIVER=" + driver),
            ("sys/class/drm/card0/device/mem_info_vram_total", "8589934592"),
            ("proc/driver/nvidia/gpus/other/information", "Model: NVIDIA Test"),
            ("sys/module/nvidia/version", "600"));
        Assert.Equal(name, string.Join(" ", computer.Graphics));
        Assert.Equal(version, computer.GraphicsDriver);
    }

    [Fact]
    public void Linux_tells_as_much_as_it_can()
    {
        var c = Linux(
            ("etc/os-release", "NAME=\"Ubuntu\"\nVERSION_ID=\"26.04\"\nVERSION_CODENAME=resolute\n"), ("proc/sys/kernel/osrelease", "7.0.1-generic\n"),
            ("proc/cpuinfo", "processor\t: 0\nmodel name\t: Fast 9\ncpu MHz\t\t: 4000.0\nphysical id\t: 0\ncore id\t\t: 0\n\nprocessor\t: 1\nmodel name\t: Fast 9\ncpu MHz\t\t: 5000.0\nphysical id\t: 0\ncore id\t\t: 0\n\nprocessor\t: 2\ncpu MHz\t\t: 3000.0\nphysical id\t: 0\ncore id\t\t: 1\n"),
            ("proc/stat", "cpu  100 10 50 800 40 0 0 0 5 0\ncpu0 1 1 1 1\n"), ("proc/loadavg", "0.52 0.58 0.59 1/389 1234\n"),
            ("proc/self/status", "Name:\tAppleCat\nVmRSS:\t  900 kB\nRssAnon:\t  300 kB\nRssFile:\t  590 kB\nRssShmem:\t  10 kB\nVmSwap:\t  2 kB\n"),
            ("proc/meminfo", "MemTotal:       16384000 kB\nMemFree: 1 kB\nMemAvailable:    8192000 kB\nSwapTotal:       2048000 kB\nSwapFree:        1024000 kB\n"),
            ("sys/class/hwmon/hwmon0/name", "nvme\n"), ("sys/class/hwmon/hwmon0/temp1_input", "30000\n"), ("sys/class/hwmon/hwmon1/name", "k10temp\n"), ("sys/class/hwmon/hwmon1/temp1_input", "45500\n"),
            ("sys/class/dmi/id/sys_vendor", "LENOVO\n"), ("sys/class/dmi/id/product_name", "21CB\n"), ("sys/class/dmi/id/product_version", "ThinkPad X1\n"),
            ("sys/class/dmi/id/board_vendor", "LENOVO\n"), ("sys/class/dmi/id/board_name", "To be filled by O.E.M.\n"),
            ("sys/class/dmi/id/board_version", "1.0\n"), ("sys/class/dmi/id/bios_vendor", "LENOVO\n"), ("sys/class/dmi/id/bios_version", "N3\n"), ("sys/class/dmi/id/bios_date", "01/02/2026\n"), ("sys/class/dmi/id/chassis_type", "10\n"),
            ("sys/devices/system/cpu/cpu0/cache/index0/level", "1\n"), ("sys/devices/system/cpu/cpu0/cache/index0/type", "Data\n"), ("sys/devices/system/cpu/cpu0/cache/index0/size", "48K\n"), ("sys/devices/system/cpu/cpu0/cache/index0/shared_cpu_list", "0-1\n"),
            ("sys/devices/system/cpu/cpu1/cache/index0/level", "1\n"), ("sys/devices/system/cpu/cpu1/cache/index0/type", "Data\n"), ("sys/devices/system/cpu/cpu1/cache/index0/size", "48K\n"), ("sys/devices/system/cpu/cpu1/cache/index0/shared_cpu_list", "0-1\n"),
            ("sys/devices/system/cpu/cpu0/cache/index3/level", "3\n"), ("sys/devices/system/cpu/cpu0/cache/index3/type", "Unified\n"), ("sys/devices/system/cpu/cpu0/cache/index3/size", "32M\n"), ("sys/devices/system/cpu/cpu0/cache/index3/shared_cpu_list", "0-2\n"),
            ("sys/class/drm/card1/device/hwmon/hwmon2/name", "amdgpu\n"), ("sys/class/drm/card1/device/hwmon/hwmon2/temp1_input", "52000\n"), ("sys/class/drm/card1/device/hwmon/hwmon2/power1_average", "35000000\n"), ("sys/class/drm/card1/device/hwmon/hwmon2/fan1_input", "1200\n"), ("sys/class/drm/card1/device/hwmon/hwmon2/freq1_input", "1900000000\n"),
            ("sys/block/sr0/device/vendor", "Cat\n"), ("sys/block/sr0/device/model", "DVD 16X\n"), ("sys/block/sr0/size", "2097151\n"),
            ("sys/class/drm/card1/device/uevent", "DRIVER=amdgpu\nPCI_ID=1002:73BF\n"), ("sys/class/drm/card1/device/mem_info_vram_total", "17163091968\n"), ("sys/class/drm/card1/device/mem_info_vram_used", "1073741824\n"),
            ("sys/class/drm/card1/device/gpu_busy_percent", "7\n"), ("sys/class/drm/card1-DP-1/status", "connected\n"), ("sys/class/drm/card1-DP-1/modes", "2560x1440\n1920x1080\n"), ("sys/class/drm/card1-HDMI-1/status", "disconnected\n"),
            ("usr/share/hwdata/pci.ids", "# All\n1001  Other\n\t73bf  Wrong\n1002  Advanced Micro Devices, Inc. [AMD/ATI]\n\t73be  Not this\n\t73bf  Navi 21 [Radeon RX 6800]\n10de  NVIDIA Corporation\n"),
            ("sys/block/nvme0n1/device/model", "Fast SSD   \n"), ("sys/block/nvme0n1/size", "3907029168\n"), ("sys/block/nvme0n1/queue/rotational", "0\n"), ("sys/block/loop0/size", "8\n"),
            ("sys/block/sda/device/model", "Old Disk\n"), ("sys/block/sda/size", "1953525168\n"), ("sys/block/sda/queue/rotational", "1\n"),
            ("proc/mounts", "/dev/nvme0n1p2 / ext4 rw 0 0\n/dev/nvme0n1p2 /var/lib/x ext4 rw 0 0\n/dev/loop0 /snap/core squashfs ro 0 0\nproc /proc proc rw 0 0\n/dev/sda1 /mnt/My\\040Files ext4 rw 0 0\n"),
            ("sys/class/power_supply/AC/type", "Mains\n"), ("sys/class/power_supply/AC/online", "0\n"), ("sys/class/power_supply/BAT0/type", "Battery\n"), ("sys/class/power_supply/BAT0/capacity", "50\n"),
            ("sys/class/power_supply/BAT0/status", "Discharging\n"), ("sys/class/power_supply/BAT0/energy_now", "20000000\n"), ("sys/class/power_supply/BAT0/energy_full", "40000000\n"),
            ("sys/class/power_supply/BAT0/energy_full_design", "50000000\n"), ("sys/class/power_supply/BAT0/power_now", "8000000\n"), ("sys/class/power_supply/BAT0/cycle_count", "123\n"),
            ("sys/firmware/acpi/platform_profile", "low-power\n"), ("var/lib/dpkg/status", "Package: a\nStatus: install ok installed\n\nPackage: b\nStatus: deinstall ok config-files\n\nPackage: c\nStatus: install ok installed\n"));
        Assert.Equal(("Ubuntu", "26.04", "Resolute", "7.0.1-generic"), (c.System, c.Release, c.Version, c.Build));
        Assert.Equal(("Fast 9", 2, 4.0, "0.52, 0.58, 0.59", 45.5), (c.Processor, c.Cores, c.SpeedNow(), c.LoadAverage(), c.Temperature()));
        Assert.Equal((160L, 1000L), c.Work());
        Assert.Equal(((16384000L * 1024, 8192000L * 1024), (2048000L * 1024, 1024000L * 1024)), (c.Memory(), c.Swap()));
        Assert.Equal(312L * 1024, c.OwnMemory());
        Assert.Equal(("LENOVO ThinkPad X1", "LENOVO", "low power", "2 (dpkg)"), (c.Model, c.Board, c.PowerPlan(), c.Packages()));
        Assert.Equal(["AMD Radeon RX 6800"], c.Graphics);
        Assert.Equal((17163091968L, 1073741824L, 7, "amdgpu"), (c.GraphicsMemory, c.GraphicsMemoryUsed(), c.GraphicsLoad(), c.GraphicsDriver));
        Assert.Equal((52.0, 35.0, "1200 rpm", 1.9), (c.GraphicsTemperature(), c.GraphicsPower(), c.GraphicsFan(), c.GraphicsSpeed()));
        Assert.Equal((("LENOVO", "To be filled by O.E.M.", "1.0"), ("LENOVO", "N3", "01/02/2026"), "laptop"), (c.BoardParts, c.FirmwareParts, c.Case));
        Assert.Equal((48L << 10, 0L, 32L << 20), c.Caches);
        Assert.Equal(["Cat DVD 16X"], c.OpticalDrives());
        Assert.Equal([new("Fast SSD", 3907029168L * 512, "NVMe SSD"), new("Old Disk", 1953525168L * 512, "hard drive")], c.Disks());
        Assert.Equal(["/", "/mnt/My Files"], c.Places());
        Assert.Equal(["/", "/mnt/My Files", "Photos", "Photos", "/media/cdrom", "/home", "Games", "/boot"],
            new[] { "/", "/mnt/My Files", "/run/media/jane/Photos", "/media/jane/Photos", "/media/cdrom", "/home/jane", "/home/jane/Games", "/boot" }.Select(c.PlaceName));
        Assert.Equal(["2560x1440"], c.Screens());
        Assert.Equal(("dark", "on", "Headphones", ""), (c.Theme(), c.Contrast(), c.Audio(), c.Microphone()));
        Assert.Equal(new Battery(50, false, false) { Left = TimeSpan.FromHours(2.5), Health = 80, Cycles = 123, Power = 8, Holds = 40 }, c.Battery());
    }

    [Fact]
    public void Linux_tells_what_is_connected_and_open()
    {
        const string Apps = "sys/fs/cgroup/user.slice/user-1000.slice/user@1000.service/app.slice/";
        static string Menu(string name, string more = "") => $"[Desktop Entry]\nType=Application\nName={name}\n{more}[Desktop Action new]\nName=New window\n";
        var before = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        try
        {
            Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", "/run/user/1000");
            var c = Linux(
                ("proc/1/comm", "systemd\n"), ("sys/firmware/efi/x", ""), ("sys/class/tpm/tpm0/tpm_version_major", "2\n"), ("proc/sys/kernel/osrelease", "6.6.1-microsoft-standard-WSL2\n"),
                ("sys/devices/cpu_core/cpus", "0-3\n"), ("sys/devices/cpu_atom/cpus", "4-6,8\n"), ("sys/devices/system/cpu/cpu0/topology/core_id", "0\n"), ("sys/devices/system/cpu/cpu1/topology/core_id", "0\n"),
                ("sys/devices/system/cpu/cpu2/topology/core_id", "4\n"), ("sys/devices/system/cpu/cpu3/topology/core_id", "4\n"),
                ("proc/loadavg", "0.52 0.58 0.59 2/1234 99\n"), ("proc/sys/fs/file-nr", "5120\t0\t9223372036854775807\n"),
                ("sys/block/sda/device/model", "Disk\n"), ("sys/block/loop0/size", "8\n"), ("proc/diskstats", "   8       0 sda 10 0 400 5 20 0 800 5 0 5 5\n   7       0 loop0 10 0 999 5 20 0 999 5 0 5 5\n"),
                ("sys/class/backlight/x/brightness", "300\n"), ("sys/class/backlight/x/max_brightness", "500\n"),
                ("sys/class/video4linux/video0/name", "HD Cam: HD Cam\n"), ("sys/class/video4linux/video1/name", "HD Cam: HD Cam\n"), ("sys/class/accel/accel0/device/vendor", "0x8086\n"),
                ("proc/bus/input/devices", "I: Bus=0019\nN: Name=\"Power Button\"\nH: Handlers=kbd event0 \n\nI: Bus=0003\nN: Name=\"Cat Keys\"\nH: Handlers=sysrq kbd leds event3 \nB: LED=7\n\n"
                    + "I: Bus=0003\nN: Name=\"Cat Mouse\"\nH: Handlers=mouse0 event4 \n\nI: Bus=0003\nN: Name=\"Cat Pad\"\nH: Handlers=event5 js0 \n"),
                ("proc/net/wireless", "Inter-| sta-|   Quality\n face | tus | link level noise\n wlan0: 0000   56.  -54.  -256        0      0\n"),
                (Apps + "app-gnome-org.cat.Browser-4711.scope/x", ""), (Apps + "app-flatpak-org.cat.Paint-12.scope/x", ""), (Apps + "app-org.cat.Notes@1a2b.service/x", ""), (Apps + "app-gnome-cat\\x2dtool-3.scope/x".Replace("\\x2d", OperatingSystem.IsWindows() ? "" : "\\x2d", StringComparison.Ordinal), ""),
                (Apps + "app-org.cat.Hidden@autostart.service/x", ""), (Apps + "dbus.socket/x", ""), (Apps + "app-gnome-org.cat.Unknown-5.scope/x", ""),
                ("usr/share/applications/org.cat.Browser.desktop", Menu("Cat Browser")), ("var/lib/flatpak/exports/share/applications/org.cat.Paint.desktop", Menu("Cat Paint")), ("usr/share/applications/org.cat.Notes.desktop", Menu("Cat Notes")),
                ("usr/share/applications/org.cat.Hidden.desktop", Menu("Hidden")), ("usr/share/applications/cat-tool.desktop", Menu("Tool", "NoDisplay=true\n")));
            Assert.Equal(("UEFI", "2.0", "systemd", "WSL", (2, 4)), (c.BootMode, c.SecurityChip, c.Starter, c.VirtualMachine, c.CoreKinds));
            Assert.Equal(((1234, 5120), (0.0, 0.0), 60, 80), (c.Running(), c.DriveSpeed(), c.Brightness(), c.WirelessSignal()));
            Assert.Equal((["HD Cam"], ["Intel NPU"]), (c.Cameras(), c.NeuralProcessors()), (a, b) => a.Item1.SequenceEqual(b.Item1) && a.Item2.SequenceEqual(b.Item2));
            Assert.Equal(["Cat Keys"], c.Keyboards());
            Assert.Equal(["Cat Mouse"], c.Mice());
            Assert.Equal(["Cat Pad"], c.Controllers());
            Assert.Equal(["Cat Browser", "Cat Notes", "Cat Paint"], c.OpenPrograms());
        }
        finally
        {
            Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", before);
        }
    }

    [Theory]
    [InlineData("VMware, Inc. VMware20,1", "VMware")]
    [InlineData("Microsoft Corporation Virtual Machine", "Hyper-V")]
    [InlineData("Microsoft Corporation Surface Laptop 7", "")]
    public void Virtual_machines_are_known(string model, string known) => Assert.Equal(known, Computer.VirtualOf(model));

    [Fact]
    public void A_computer_that_tells_nothing_breaks_nothing()
    {
        var c = Linux();
        Assert.Equal(("Linux", "", "", 0, 0.0), (c.System, c.Release, c.Processor, c.Cores, c.Speed));
        Assert.Null(c.Work());
        Assert.Null(c.Battery());
        Assert.Null(c.Temperature());
        Assert.Null(c.GraphicsLoad());
        Assert.Empty(c.Graphics);
        Assert.Empty(c.Disks());
        Assert.Equal(["/"], c.Places());
        Assert.Equal(("", 0, ""), (c.MemoryKind, c.MemoryModules.Used, c.Packages()));
        Assert.Equal(("", ""), (LinuxComputer.Run("applecat-there-is-no-such-command", []), Computer.Named("Default string", "To be filled by O.E.M.")));
    }

    /// <summary>The system's own commands are asked, and not what lies in the folder that AppleCat was started from.</summary>
    [Fact]
    public void Commands_are_not_looked_for_in_the_current_folder()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no such commands.");
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (mark, before) = (Path.Combine(_folder, "mark"), Directory.GetCurrentDirectory());
        string[] names = ["applecat-only-here", "uname"];
        foreach (var name in names)
        {
            var file = Path.Combine(_folder, name);
            File.WriteAllText(file, $"#!/bin/sh\necho {name} >> '{mark}'\necho meow\n");
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        Directory.SetCurrentDirectory(_folder);
        try
        {
            Assert.Equal("", LinuxComputer.Run(names[0], []));
            Assert.DoesNotContain("meow", LinuxComputer.Run(names[1], []), StringComparison.Ordinal);
            Assert.NotEmpty(LinuxComputer.Run(names[1], []));
        }
        finally
        {
            Directory.SetCurrentDirectory(before);
        }

        Assert.False(File.Exists(mark), "a command in the current folder ran");
    }

    [Fact]
    public void Firmware_tells_the_processor_and_the_memory()
    {
        static byte[] One(byte kind, int length, params (int At, int Value)[] words)
        {
            var one = new byte[length];
            (one[0], one[1]) = (kind, (byte)length);
            foreach (var (at, value) in words)
            {
                (one[at], one[at + 1]) = ((byte)value, (byte)(value >> 8));
            }

            return [.. one, .. "Maker\0LGA1700\0Meow-5600\0\0"u8];
        }

        byte[] table =
        [
            .. One(3, 0x16, (0x05, 0x8A)), .. One(4, 0x30, (0x04, 2), (0x12, 100), (0x18, 0x41), (0x23, 14)),
            .. One(16, 0x17, (0x05, 3), (0x09, 0x0800)), .. One(16, 0x17, (0x05, 4), (0x09, 0x0100)),
            .. One(17, 0x28, (0x0C, 16384), (0x12, 0x22), (0x15, 5600), (0x17, 1), (0x1A, 3), (0x20, 5200)), .. One(4, 0x30, (0x18, 0x00), (0x23, 99)), .. One(17, 0x28, (0x0C, 16384), (0x12, 0x22), (0x15, 5600), (0x20, 5200)),
            .. One(17, 0x28, (0x0C, 16384), (0x12, 0x22), (0x15, 5600), (0x20, 5200)), .. One(17, 0x28), .. One(127, 4),
        ];
        var read = Firmware.Read(table);
        Assert.Equal(
            new Firmware(14, "DDR5, 5200 MT/s", 3, 4)
            {
                Socket = "LGA1700",
                Bus = 100,
                MemoryMost = 128L << 30,
                MemoryMaker = "Maker Meow-5600",
                Case = 10,
            },
            read);
        Assert.Equal(("laptop", "L1 1.4 MB, L2 24 MB, L3 36 MB", "L2 512 KB"),
            (Firmware.CaseOf(read.Case), SystemInfoPlugin.Caches((1408 << 10, 24 << 20, 36 << 20)), SystemInfoPlugin.Caches((0, 512 << 10, 0))));

        // Cut off anywhere, it says less and never fails.
        for (var i = 0; i < table.Length; i++)
        {
            Assert.InRange(Firmware.Read(table.AsSpan(0, i)).Slots, 0, 4);
        }
    }

    [Fact]
    public void Screens_say_their_name_and_size()
    {
        var edid = new byte[128];
        new byte[] { 0, 255, 255, 255, 255, 255, 255, 0 }.CopyTo(edid, 0);

        // 2560x1440 at 60 Hz with 241.5 MHz, 597 by 336 mm.
        new byte[] { 0x56, 0x5E, 0x00, 0xA0, 0xA0, 0xA0, 0x29, 0x50, 0x30, 0x20, 0x35, 0x00, 0x55, 0x50, 0x21, 0, 0, 0x1A }.CopyTo(edid, 54);
        new byte[] { 0, 0, 0, 0xFC, 0 }.CopyTo(edid, 72);
        "Cat View\n    "u8.CopyTo(edid.AsSpan(77));
        var screen = ScreenFacts.Read(edid)!;
        Assert.Equal(("Cat View, 27 inch", 2560, 1440, 60), (screen.ToString(), screen.Width, screen.Height, screen.Rate));
        Assert.Equal("27 inch screen", (screen with { Name = "" }).ToString());
        Assert.Null(ScreenFacts.Read(edid.AsSpan(0, 100)));
        Assert.Null(ScreenFacts.Read(new byte[128]));
    }

    [Fact]
    public void The_status_bar_shows_what_the_user_turned_on() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        Install(t, typeof(SystemInfoPlugin));
        t.App.Tick();
        Assert.Empty(t.App.Extensions.StatusTexts);

        Assert.True(await Type(t, "/set SystemInfo.statusbar_format [$cores threads][, $nothing]"));
        Assert.True(await Type(t, "/set SystemInfo.statusbar on"));
        for (var i = 0; i < 100 && t.App.Extensions.StatusTexts.Count == 0; i++)
        {
            t.App.Tick();
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        Assert.StartsWith($"{Environment.ProcessorCount} threads", Assert.Single(t.App.Extensions.StatusTexts), StringComparison.Ordinal);
    });

    [Fact]
    public void Short_commands_tell_what_is_asked_for_most() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        Install(t, typeof(SystemInfoPlugin));
        // A Mac doesn't tell the most.
        var most = OperatingSystem.IsMacOS() ? "" : @", at most \d+ MB";
        await Says(t, "/appstats -me", $@"AppleCat has been open for \d+\w.*, was opened 1 time and was open for \d+\w.* in all\. It uses \d+ MB of memory{most}, and took .+ of processor time$");
        await Says(t, "/sysmem", @"Memory: .+ of .+ in use \(\d+%\), .+ free$");
        await Says(t, "/diskspace -me", "Free space: .+");
        Assert.False(await Type(t, "/netstats dogs"));
    });

    [Theory]
    [InlineData("$sysinfo.apps", "/apps -me", "Open programs: .+", "No open programs were reported")]
    [InlineData("$sysinfo.adaptertraffic", "/netstats", "Network traffic since the computer was started .+ ago: .+ received, .+ sent", "No network traffic was reported")]
    public void Short_commands_that_need_running_programs_or_a_network(string variable, string command, string pattern, string reason) => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        Install(t, typeof(SystemInfoPlugin));
        // One that this system doesn't have stays as it is written.
        Assert.SkipWhen(Variables.Fill(variable, t.Network) is var filled && (filled.Length == 0 || filled == variable), reason);
        await Says(t, command, pattern);
    });

    private static async Task Says(TestApp t, string command, string pattern)
    {
        Assert.True(await Type(t, command), command + ": " + t.Listener.Said[^1]);
        Assert.Matches(pattern, t.Listener.Said[^1]);
        Assert.DoesNotContain("$", t.Listener.Said[^1], StringComparison.Ordinal);
        Assert.DoesNotContain("[", t.Listener.Said[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void What_IRC_took_is_told() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config(), folder: Path.Combine(_folder, "data")) { Server = server };
        Install(t, typeof(SystemInfoPlugin));
        Assert.False(await Type(t, "/netstats applecat"));
        Assert.EndsWith("Nothing has come from an IRC network yet", t.Listener.Said[^1], StringComparison.Ordinal);
        await t.App.StartAsync();
        await server.Accept();
        await t.Until(() => t.Network.Moved.LinesReceived >= 4, "lines came");
        Assert.True(await Type(t, "/netstats applecat -me"));
        Assert.Matches(@"IRC traffic since AppleCat was opened .+ ago: \d+ \w+ received, \d+ \w+ sent, \d+ lines received, \d+ lines sent\. In all: \d+ \w+ received, \d+ \w+ sent, \d+ lines received, \d+ lines sent$", t.Listener.Said[^1]);
        Assert.Contains(t.Network.Server.Lines, l => l.Text.StartsWith(t.Network.Title + ": ", StringComparison.Ordinal) && l.Text.EndsWith("sent", StringComparison.Ordinal));
        Assert.DoesNotContain(await server.Rest(t), l => l.Contains("PRIVMSG", StringComparison.Ordinal));
    });

    /// <summary>These commands take commas too, so nothing may go out where -me is beside one.</summary>
    [Fact]
    public void What_is_only_for_the_user_never_goes_out() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config("#a"), folder: Path.Combine(_folder, "data")) { Server = server };
        Install(t, typeof(SystemInfoPlugin));
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :me ann", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a") is { IsIn: true }, "the channel");
        var channel = t.Conversation("#a");
        foreach (var text in new[] { "/sysinfo cores,-me", "/sysinfo -me,cores", "/sysinfo cores, -ME", "/sysinfo cores ,-Me,", "/sysinfo\t-me", "/sysinfo ,-me", "/sysmem ,-me", "/netstats applecat,-me" })
        {
            Assert.True(await Commands.TypedAsync(t.App, channel, text), text + ": " + t.App.Announcer.Last);
        }

        foreach (var text in new[] { "/sysinfo cores.-me", "/sysinfo cores;-me", "/sysmem --me", "/screens me", "/appstats all" })
        {
            Assert.False(await Commands.TypedAsync(t.App, channel, text), text);
        }

        // This one is for everyone, and the only one that is.
        Assert.True(await Commands.TypedAsync(t.App, channel, "/sysinfo cores"));
        Assert.EndsWith($":Threads: {Environment.ProcessorCount}", await server.Expect("PRIVMSG"), StringComparison.Ordinal);
        Assert.Single(await server.Rest(t), l => l.Contains("PRIVMSG", StringComparison.Ordinal));
    });

    [Fact]
    public void How_often_AppleCat_was_open_is_counted_once_for_each_time()
    {
        var (file, now) = (Path.Combine(_folder, "usage.txt"), new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc));
        HashSet<int> open = [];
        AppUsage Open(DateTime started, int process)
        {
            open.Add(process);
            return new(file, process, started, () => now, (id, _) => open.Contains(id));
        }

        var first = Open(now, 1);
        now += TimeSpan.FromHours(2);
        first.Keep();
        Assert.Equal((1, TimeSpan.FromHours(2)), (first.Runs, first.All));

        // The plugin was loaded again, and AppleCat is the same.
        var again = Open(now.AddHours(-2).AddMilliseconds(300), 1);
        Assert.Equal((1, 2), (again.Runs, Math.Round(again.All.TotalHours, 3)));
        open.Clear();
        now += TimeSpan.FromHours(10);
        var second = Open(now, 2);
        now += TimeSpan.FromHours(1);
        Assert.Equal((2, TimeSpan.FromHours(1), TimeSpan.FromHours(3)), (second.Runs, second.Now, second.All));

        // Another that is started in the same second is one of its own, and neither forgets the other.
        var third = Open(now.AddHours(-1).AddSeconds(1), 3);
        now += TimeSpan.FromHours(1);
        second.Keep();
        third.Keep();
        second.Keep();
        Assert.Equal((3, 3, 6), (second.Runs, third.Runs, Math.Round(second.All.TotalHours, 2)));
        Assert.Equal(6, Math.Round(third.All.TotalHours, 2));
        open.Clear();
        now += TimeSpan.FromHours(1);
        var fourth = Open(now, 4);
        Assert.Equal((4, 6), (fourth.Runs, Math.Round(fourth.All.TotalHours, 2)));
        Assert.Equal(["usage.txt"], Directory.EnumerateFiles(_folder, "usage*").Select(Path.GetFileName));

        // What an older version kept goes on, also in the same run.
        File.WriteAllText(file, $"5 7200 {now.Ticks} 60");
        Assert.Equal((5, 2), (Open(now, 5).Runs, Math.Round(Open(now, 5).All.TotalHours, 2)));
        File.WriteAllText(file, $"5 7200 {now.AddHours(-3).Ticks} 3600");
        Assert.Equal((6, 3), (Open(now, 5).Runs, Math.Round(Open(now, 5).All.TotalHours, 2)));

        // What IRC took is added up over all of them, and a network that is removed doesn't take its own back.
        File.Delete(file);
        open.Clear();
        var moved = new IrcTraffic(10, 1000, 2, 200);
        AppUsage Counting(int process)
        {
            open.Add(process);
            return new(file, process, now, () => now, (id, _) => open.Contains(id), () => moved);
        }

        var counting = Counting(7);
        moved = new(5, 500, 1, 100);
        Assert.Equal(new(10, 1000, 2, 200), counting.AllTraffic);
        counting.Keep();
        open.Clear();
        now += TimeSpan.FromHours(1);
        moved = default;
        counting = Counting(8);
        Assert.Equal(new(10, 1000, 2, 200), counting.AllTraffic);
        moved = new(1, 100, 1, 50);
        Assert.Equal(new(11, 1100, 3, 250), counting.AllTraffic);
        counting.Keep();
        Assert.Equal(new(11, 1100, 3, 250), Counting(8).AllTraffic);

        // A file that something broke doesn't stop anything.
        File.WriteAllText(file, "no");
        Assert.Equal(1, Open(now, 6).Runs);
    }

    [Fact]
    public async Task What_is_let_go_of_is_not_asked_any_more()
    {
        using var isAsked = new ManualResetEventSlim();
        using var mayAnswer = new ManualResetEventSlim();
        var (isOpen, count) = (false, 0);
        var card = new Lent<int>(() =>
        {
            isOpen = true;
            return 7;
        }, _ => (isOpen, count) = (false, count + 1));
        Assert.False(isOpen);
        var asking = Task.Run(() => card.Ask(it =>
        {
            isAsked.Set();
            mayAnswer.Wait(TimeSpan.FromSeconds(20));
            return isOpen ? (int?)it : -1;
        }), TestContext.Current.CancellationToken);
        Assert.True(isAsked.Wait(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));

        // It is unloaded in the middle of an answer, which still comes.
        var unloading = Task.Run(card.Dispose, TestContext.Current.CancellationToken);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.False(unloading.IsCompleted);
        mayAnswer.Set();
        Assert.Equal(7, await asking);
        await unloading;
        Assert.Null(card.Ask(it => (int?)it));
        card.Dispose();
        Assert.Equal((false, 1), (isOpen, count));
    }

    [Fact]
    public void Everything_is_in_the_presets_for_everything() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        var it = Install(t, typeof(SystemInfoPlugin));
        Assert.True(await Type(t, "/sysinfo list"));
        var personal = t.Network.Server.Lines.Where(l => l.Text.EndsWith("(says something about you)", StringComparison.Ordinal)).Select(l => l.Text.Split(',')[0]).ToHashSet();
        Assert.NotEmpty(personal);
        HashSet<string> Used(int preset) => [.. System.Text.RegularExpressions.Regex.Matches(it.OwnSettings[0].Presets.Where(p => p.Name.StartsWith("Everything", StringComparison.Ordinal)).ElementAt(preset).Value, @"\$(\w+)").Select(m => m.Groups[1].Value)];

        if (Environment.GetEnvironmentVariable("APPLECAT_SHOW") is { } show)
        {
            await File.WriteAllLinesAsync(show, t.Network.Server.Lines.Select(l => l.Text).Where(l => !l.EndsWith("(says something about you)", StringComparison.Ordinal)));
        }

        // Some are part of another that is in it, as the main screen is among all of them.
        string[] parts = ["screen", "boardmaker", "boardname", "boardversion", "biosmaker", "biosversion", "biosdate", "download", "upload", "received", "sent", "diskread", "diskwrite", "started", "drivespace", "storagefree", "storagetotal"];
        var all = it.Variables.Select(v => v.Name).Except(parts).ToHashSet();
        Assert.True(all.SetEquals(Used(1)), string.Join(' ', all.Except(Used(1))));
        Assert.True(all.Except(personal).ToHashSet().SetEquals(Used(0)));
    });

    [Fact]
    public void Presets_only_use_variables_that_there_are() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        foreach (var plugin in new[] { typeof(NowPlayingPlugin), typeof(SystemInfoPlugin) })
        {
            var it = Install(t, plugin);
            var known = it.Variables.Select(v => v.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Assert.True(known.Count > 10);
            foreach (var setting in it.OwnSettings.Where(s => s.HasVariables))
            {
                Assert.Equal(setting.Usual, setting.Presets[0].Value);
                foreach (var (_, value) in setting.Presets)
                {
                    Assert.All(System.Text.RegularExpressions.Regex.Matches(value, @"\$(\w+)").Select(m => m.Groups[1].Value), v => Assert.Contains(v, known));
                }
            }
        }
    });

    [Theory]
    [InlineData(3600)]
    [InlineData(-3600)]
    public void A_jump_of_the_clock_is_not_playing_time(int jump)
    {
        var watch = new TrackWatch();
        var now = DateTimeOffset.UnixEpoch;
        IReadOnlyList<string> See(string track, int seconds)
        {
            now = now.AddSeconds(seconds);
            return watch.See(track, now, ["Net/#a"], TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(20));
        }

        Assert.Empty(See("One", 0));
        Assert.Empty(See("Two", 5));
        Assert.Empty(See("Two", 10));
        Assert.Equal(["Net/#a"], See("Two", 5));
        Assert.Empty(See("Three", 5));
        Assert.Empty(See("Three", jump));
        if (jump < 0)
        {
            Assert.Empty(See("Three", 10));
        }

        Assert.Equal(["Net/#a"], See("Three", 5));
    }

    [Fact]
    public void A_track_is_announced_once_it_has_played_for_a_while()
    {
        var watch = new TrackWatch();
        var now = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
        IReadOnlyList<string> See(string? track, int seconds)
        {
            // Keep checking while it plays, and count every announcement.
            var told = new List<string>();
            do
            {
                var tick = Math.Min(5, seconds);
                now = now.AddSeconds(tick);
                told.AddRange(watch.See(track, now, ["Net/#a"], TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(3)));
                seconds -= tick;
            }
            while (seconds > 0);
            return told;
        }

        // What played already is no news, and one that is skipped isn't told.
        Assert.Empty(See("One", 0));
        Assert.Empty(See("One", 60));
        Assert.Empty(See("Two", 5));
        Assert.Empty(See("Three", 5));
        Assert.Empty(See("Three", 20));

        // Pausing doesn't count as playing.
        Assert.Empty(See(null, 5));
        Assert.Empty(See(null, 300));
        Assert.Empty(See("Three", 5));
        Assert.Equal(["Net/#a"], See("Three", 5));
        Assert.Empty(See("Three", 200));

        // The next only after three minutes in the same place, and never the same twice.
        Assert.Empty(See("Four", 0).Concat(See("Three", 5)));
        Assert.Equal(["Net/#a"], See("Five", 0).Concat(See("Five", 30)));
        Assert.Empty(See("Six", 5).Concat(See("Six", 60)));
        Assert.Equal(["Net/#a"], See("Six", 120));
    }

    [Fact]
    public void Turning_it_on_announces_what_plays_already()
    {
        var watch = new TrackWatch();
        var now = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
        IReadOnlyList<string> See(bool a, bool b)
        {
            now = now.AddSeconds(20);
            return watch.See("One", now, watch.Look([("Net/#a", a), ("Net/#b", b)]), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(3));
        }

        // It was on in the first when AppleCat started, and the user turns it on in the second.
        Assert.Empty(See(true, false));
        Assert.Empty(See(true, false));
        Assert.Empty(See(true, false));
        Assert.Equal(["Net/#b"], See(true, true));
        Assert.Empty(See(true, true));
        Assert.Empty(See(true, false));
        Assert.Equal(["Net/#b"], See(true, true));
    }

    [Fact]
    public void Files_tell_what_their_player_does_not()
    {
        // A second of silence, as a WAV file.
        var file = Path.Combine(_folder, "a_quiet_song.wav");
        using (var to = new BinaryWriter(File.Create(file)))
        {
            to.Write("RIFF"u8);
            to.Write(36 + 176400);
            to.Write("WAVEfmt "u8);
            to.Write(16);
            to.Write((short)1);
            to.Write((short)2);
            to.Write(44100);
            to.Write(176400);
            to.Write((short)4);
            to.Write((short)16);
            to.Write("data"u8);
            to.Write(176400);
            to.Write(new byte[176400]);
        }

        var facts = AudioFiles.Read(file)!;
        Assert.Equal((44100, 2, 1.0, "WAV"), (facts.SampleRate, facts.Channels, Math.Round(facts.Length.TotalSeconds, 2), facts.Format));
        Assert.True(facts.Bitrate > 1000 && facts.Format.Length > 0);
        var its = AudioFiles.Join(new("Song", "Winamp") { Album = "Mine", Length = TimeSpan.FromSeconds(9) }, facts);
        Assert.Equal(("Song", "Mine", 9, 44100), (its.Title, its.Album, its.Length.TotalSeconds, its.SampleRate));
        File.WriteAllText(file + ".mp3", "not music");
        Assert.True(AudioFiles.Read(file + ".mp3") is null or { Bitrate: 0 } or { Length.TotalSeconds: < 1 });
        Assert.Null(AudioFiles.Read(Path.Combine(_folder, "gone.mp3")));
        Assert.Equal(("a quiet song", "music"), FileNames.Read("a_quiet_song.wav"));
    }

    [Fact]
    public void What_plays_is_chosen_among_the_players()
    {
        Playing[] all = [new("Paused", "Spotify") { IsPlaying = false }, new("", "Steam"), new("Video", "Brave"), new("Song", "Foobar2000") { Artist = "Ann" }];
        Assert.Equal("Video", NowPlayingPlugin.Choose(all, "", takesPaused: false)?.Track);
        Assert.Equal("Ann - Song", NowPlayingPlugin.Choose(all, "edge, brave", takesPaused: true)?.Track);
        Assert.Null(NowPlayingPlugin.Choose(all, "Brave,Foobar2000", takesPaused: false));
        Assert.Equal("Paused", NowPlayingPlugin.Choose(all, "Brave,Foobar2000", takesPaused: true)?.Track);
        Assert.Equal("Ann - Song", NowPlayingPlugin.Choose(all, "", takesPaused: true, "Advert*\nvideo")?.Track);
        Assert.Equal("Paused", NowPlayingPlugin.Choose(all, "", takesPaused: true, "ann - *\nvideo")?.Track);
        Assert.Equal("Ann - Song", NowPlayingPlugin.Choose(all, "", takesPaused: true, "", "vlc, Spotify, foobar2000, brave")?.Track);
        Assert.Equal("Video", NowPlayingPlugin.Choose(all, "", takesPaused: false, "", "VLC")?.Track);
    }

    [Fact]
    public void Commands_are_asked_again_only_after_a_while_and_never_waited_for_twice()
    {
        var count = 0;
        using var slow = new ManualResetEventSlim();
        var waits = 0;
        var it = new SystemInfo.Remembered((command, words) =>
        {
            Interlocked.Increment(ref count);
            if (command == "slow")
            {
                slow.Wait(TimeSpan.FromSeconds(20));
            }

            return command + string.Concat(words);
        }, task => ++waits != 3 && task.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Equal(("ab", "ab", "ac"), (it.Ask("a", ["b"]), it.Ask("a", ["b"]), it.Ask("a", ["c"])));
        Assert.Equal(2, count);
        try
        {
            Assert.Equal("", it.Ask("slow", []));
        }
        finally
        {
            slow.Set();
        }

        Assert.Equal("slow", it.Ask("slow", []));
        Assert.Equal(3, count);
        Assert.True(waits >= 3);
    }

    [Theory]
    [InlineData("vlc", "Ann - Song - VLC media player", "VLC", "Ann", "Song", "", true)]
    [InlineData("vlc", "Ann - Song - Lecteur multimédia VLC", "VLC", "Ann", "Song", "", true)]
    [InlineData("vlc", "A Film - Part 2.mkv - VLC media player", "VLC", "", "A Film - Part 2", "video", true)]
    [InlineData("vlc", "song.with.dots.mp3 - VLC media player", "VLC", "", "song.with.dots", "music", true)]
    [InlineData("vlc", "VLC media player", null, null, null, null, true)]
    [InlineData("vlc", "Current Media Information", null, null, null, null, true)]
    [InlineData("foobar2000", "Ann - [Album #03] Song  [foobar2000]", "foobar2000", "Ann", "Song", "music", true)]
    [InlineData("foobar2000", "Song [foobar2000 v2.1]", "foobar2000", "", "Song", "music", true)]
    [InlineData("foobar2000", "foobar2000 v2.1", null, null, null, null, true)]
    [InlineData("winamp", "12. Ann - Song - Winamp", "Winamp", "Ann", "Song", "music", true)]
    [InlineData("winamp", "12. Ann - Song - Winamp [Paused]", "Winamp", "Ann", "Song", "music", false)]
    [InlineData("winamp", "12. Ann - Song - Winamp [Stopped]", null, null, null, null, true)]
    [InlineData("winamp", "g - Winamp *** 12. Ann - Son", "Winamp", "Ann", "Song", "music", true)]
    [InlineData("winamp", "** 12. Ann - Song - Winamp *", "Winamp", "Ann", "Song", "music", true)]
    [InlineData("mpv", "clip.webm - mpv", "mpv", "", "clip", "video", true)]
    [InlineData("mpv", "No file - mpv", null, null, null, null, true)]
    [InlineData("notepad", "vlc - VLC media player", null, null, null, null, true)]
    public void Titles_of_windows_tell_what_plays(string program, string title, string? player, string? artist, string? track, string? type, bool isPlaying)
    {
        var its = WindowTitles.Read(program, title);
        Assert.Equal((player, artist, track, type, isPlaying), (its?.Player, its?.Artist, its?.Title, its?.Type, its?.IsPlaying ?? true));
    }

#if WINDOWS
    [Theory]
    [InlineData("Spotify.exe", "Spotify")]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify")]
    [InlineData("Brave", "Brave")]
    [InlineData("Brave.ABCDEF", "Brave")]
    [InlineData("MSEdge", "Edge")]
    [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", "Media Player")]
    [InlineData("Microsoft.ZuneVideo_8wekyb3d8bbwe!Microsoft.ZuneVideo", "Movies & TV")]
    [InlineData("AppleInc.AppleMusicWin_nzyj5cx40ttqa!AppleMusicWin", "Apple Music")]
    [InlineData("AppleInc.AppleTVWin_nzyj5cx40ttqa!AppleInc.AppleTVWin", "Apple TV")]
    [InlineData("Someone.GoodPlayer_abc!Someone.Something", "GoodPlayer")]
    [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!App", "Media Player")]
    [InlineData("Someone.GoodPlayer_abc!App", "GoodPlayer")]
    [InlineData("com.squirrel.TIDAL.TIDAL", "TIDAL")]
    [InlineData("308046B0AF4A39CB", "Firefox")]
    [InlineData(@"{6D809377}\foobar2000\foobar2000.exe", "foobar2000")]
    [InlineData("vlc.exe", "VLC")]
    [InlineData("", "")]
    public void Players_have_readable_names(string id, string name) => Assert.Equal(name, Players.Name(id));
#endif

    [Theory]
    [InlineData(0, "")]
    [InlineData(65, "1:05")]
    [InlineData(3725, "1:02:05")]
    public void Lengths_are_written_as_players_do(int seconds, string text) => Assert.Equal(text, NowPlayingPlugin.Length(TimeSpan.FromSeconds(seconds)));

#if WINDOWS
    [Theory]
    [InlineData("Firefox", "firefox", true)]
    [InlineData("F0DC299D809B9700", "zen", true)]
    [InlineData("Edge", "msedge", true)]
    [InlineData("Brave", "chrome", false)]
    [InlineData("Spotify", "firefox", false)]
    public void Only_the_browser_that_plays_is_asked(string player, string program, bool isIt) => Assert.Equal(isIt, WindowsBrowsers.IsPlayer(player, program));
#endif
}
