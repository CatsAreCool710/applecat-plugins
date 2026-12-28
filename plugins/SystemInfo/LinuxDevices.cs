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

namespace SystemInfo;

// What is connected to the computer, by name, and what else Linux tells in its files.
internal sealed partial class LinuxComputer
{
    // ---- What it starts and works with.

    public override string BootMode => Text("proc/1/comm").Length == 0 ? "" : Directory.Exists(Path.Combine(root, "sys/firmware/efi")) ? "UEFI" : Text("sys/class/dmi/id/product_name").Length > 0 ? "BIOS" : "";

    public override string SecurityChip => Text("sys/class/tpm/tpm0/tpm_version_major") switch { "1" => "1.2", "2" => "2.0", _ => "" };

    public override string Starter => Text("proc/1/comm");

    public override string VirtualMachine => Build.Contains("microsoft", StringComparison.OrdinalIgnoreCase) ? "WSL" : base.VirtualMachine;

    public override (int Fast, int Saving) CoreKinds
    {
        get
        {
            // Those that save power run one thread each, and of the others two threads can be one core.
            var saving = Numbers(Text("sys/devices/cpu_atom/cpus")).Count();
            var fast = Numbers(Text("sys/devices/cpu_core/cpus")).Select(c => Text($"sys/devices/system/cpu/cpu{c}/topology/core_id")).Distinct().Count();
            return saving > 0 && fast > 0 ? (fast, saving) : default;
        }
    }

    /// <summary>All numbers of a list such as 0-7,16.</summary>
    private static IEnumerable<int> Numbers(string list) => list.Split(',', StringSplitOptions.RemoveEmptyEntries).SelectMany(p =>
        p.Split('-') is [var from, .. var to] && int.TryParse(from, CultureInfo.InvariantCulture, out var first)
            ? Enumerable.Range(first, to is [var end] && int.TryParse(end, CultureInfo.InvariantCulture, out var last) && last >= first ? Math.Min(last - first + 1, 4096) : 1) : []);

    // The fourth part of the load is such as 2/1234: how many work of how many there are.
    public override (int Threads, int Handles) Running() =>
        Text("proc/loadavg").Split(' ') is [_, _, _, var some, ..] && some.Split('/') is [_, var all] && int.TryParse(all, CultureInfo.InvariantCulture, out var threads)
            ? (threads, Text("proc/sys/fs/file-nr").Split('\t') is [var open, ..] && int.TryParse(open, CultureInfo.InvariantCulture, out var files) ? files : 0) : default;

    public override (double Read, double Written)? DriveSpeed()
    {
        if (Moved() is not { } before)
        {
            return null;
        }

        var from = TimeProvider.System.GetTimestamp();
        Thread.Sleep(250);
        var time = TimeProvider.System.GetElapsedTime(from).TotalSeconds;
        return Moved() is { } after ? (Math.Max(0, after.Read - before.Read) / time, Math.Max(0, after.Written - before.Written) / time) : null;
    }

    /// <summary>Bytes, on all drives that are things. A sector is always 512 here.</summary>
    private (long Read, long Written)? Moved()
    {
        var drives = Folders("sys/block").Where(d => Directory.Exists(Path.Combine(root, d, "device"))).Select(d => d[(d.LastIndexOf('/') + 1)..]).ToHashSet();
        var lines = Lines("proc/diskstats").Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(l => l.Length > 9 && drives.Contains(l[2])).ToList();
        long Sum(int at) => lines.Sum(l => long.TryParse(l[at], CultureInfo.InvariantCulture, out var sectors) ? sectors * 512 : 0);
        return lines.Count == 0 ? null : (Sum(5), Sum(9));
    }

    // ---- The screen.

    public override int? Brightness() => Folders("sys/class/backlight").Select(b => (Now: Number(b + "/brightness"), Most: Number(b + "/max_brightness"))).FirstOrDefault(b => b.Most > 0) is { Most: > 0 } level
        ? (int)Math.Clamp(Math.Round(level.Now * 100.0 / level.Most), 0, 100) : null;

    // ---- What is connected.

    public override IReadOnlyList<string> Cameras() => [.. Folders("sys/class/video4linux").Select(c => Text(c + "/name"))
        .Select(n => n.Split(':') is [var one, var same] && one.Trim() == same.Trim() ? one.Trim() : n).Where(n => n.Length > 0).Distinct()];

    public override IReadOnlyList<string> Bluetooth() => [.. Folders("sys/class/bluetooth").Where(b => b[(b.LastIndexOf('/') + 1)..] is var name && name.StartsWith("hci", StringComparison.Ordinal) && !name.Contains(':', StringComparison.Ordinal))
        .Select(b => Named(Text(b + "/device/../manufacturer"), Text(b + "/device/../product")) is { Length: > 0 } name ? name : "yes").Distinct()];

    public override IReadOnlyList<string> NeuralProcessors() => [.. Folders("sys/class/accel").Select(a => Text(a + "/device/vendor") switch { "0x8086" => "Intel NPU", "0x1022" => "AMD NPU", _ => "" }).Where(n => n.Length > 0).Distinct()];

    public override IReadOnlyList<string> Keyboards() => Inputs(static (handlers, keys) => handlers.Contains("kbd") && keys);

    public override IReadOnlyList<string> Mice() => Inputs(static (handlers, _) => handlers.Any(h => h.StartsWith("mouse", StringComparison.Ordinal)));

    public override IReadOnlyList<string> Controllers() => Inputs(static (handlers, _) => handlers.Any(h => h.StartsWith("js", StringComparison.Ordinal)));

    /// <summary>What people type and point with. Buttons such as that for power are keyboards too, but have no lights for Caps Lock and the like.</summary>
    private List<string> Inputs(Func<string[], bool, bool> isIt)
    {
        var found = new List<string>();
        var (name, handlers, keys) = ("", Array.Empty<string>(), false);
        foreach (var line in Lines("proc/bus/input/devices").Append(""))
        {
            if (line.StartsWith("N: Name=", StringComparison.Ordinal))
            {
                name = line[8..].Trim().Trim('"');
            }
            else if (line.StartsWith("H: Handlers=", StringComparison.Ordinal))
            {
                handlers = line[12..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            }
            else if (line.StartsWith("B: LED=", StringComparison.Ordinal))
            {
                keys = true;
            }
            else if (line.Length == 0)
            {
                if (name.Length > 0 && isIt(handlers, keys) && !found.Contains(name))
                {
                    found.Add(name);
                }

                (name, handlers, keys) = ("", [], false);
            }
        }

        return found;
    }

    public override int? WirelessSignal() => Lines("proc/net/wireless").Skip(2).Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        .Where(l => l.Length > 3 && double.TryParse(l[2].TrimEnd('.'), CultureInfo.InvariantCulture, out _))
        .Select(l => (int?)Math.Clamp(Math.Round(double.Parse(l[2].TrimEnd('.'), CultureInfo.InvariantCulture) * 100 / 70), 0, 100)).FirstOrDefault();

    // ---- Open programs. Desktops start each in a place of its own, which has the name of its .desktop file.

    public override IReadOnlyList<string> OpenPrograms()
    {
        var user = global::System.Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } own ? own[(own.TrimEnd('/').LastIndexOf('/') + 1)..].TrimEnd('/') : "1000";
        var found = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var place in Folders($"sys/fs/cgroup/user.slice/user-{user}.slice/user@{user}.service/app.slice"))
        {
            var name = place[(place.LastIndexOf('/') + 1)..];
            if (!name.StartsWith("app-", StringComparison.Ordinal) || name.EndsWith(".slice", StringComparison.Ordinal) || name.Contains("@autostart", StringComparison.Ordinal))
            {
                continue;
            }

            // Such as app-gnome-org.gnome.Nautilus-4711.scope, app-flatpak-org.gimp.GIMP-12.scope or app-org.kde.kate@1a2b.service.
            name = name[4..name.LastIndexOf('.')].Split('@')[0].Replace(@"\x2d", "\u0001", StringComparison.Ordinal);
            var parts = name.Split('-').ToList();
            if (parts.Count > 1 && parts[^1].All(char.IsAsciiDigit))
            {
                parts.RemoveAt(parts.Count - 1);
            }

            var id = parts[^1].Replace('\u0001', '-');
            if (Called(id) is { Length: > 0 } called)
            {
                found.Add(called);
            }
        }

        return [.. found];
    }

    /// <summary>What a program is called in the menu. One that isn't in there is no program that people open.</summary>
    private string Called(string id)
    {
        foreach (var folder in new[] { "usr/share/applications", "usr/local/share/applications", "var/lib/flatpak/exports/share/applications", "var/lib/snapd/desktop/applications" })
        {
            var entry = Pairs(Lines($"{folder}/{id}.desktop").SkipWhile(l => l.Trim() != "[Desktop Entry]").Skip(1).TakeWhile(l => !l.StartsWith('[')), '=');
            if (Of(entry, "Name") is { Length: > 0 } name)
            {
                return Of(entry, "NoDisplay") == "true" ? "" : name;
            }
        }

        return "";
    }
}
