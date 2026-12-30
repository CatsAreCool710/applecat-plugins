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

using System.Diagnostics;

namespace SystemInfo;

/// <summary>What a system tells about the computer. Whatever it can't tell is empty, null or 0.</summary>
internal abstract class Computer
{
    /// <summary>The system, such as Windows or Fedora Linux.</summary>
    public abstract string System { get; }

    public virtual string Release => "";

    public virtual string Edition => "";

    public virtual string Version => "";

    /// <summary>The build of Windows, or the kernel of Linux.</summary>
    public virtual string Build => "";

    public virtual string Model => "";

    public virtual string Board => "";

    public virtual string Firmware => "";

    /// <summary>The maker, the name and the version of the main board.</summary>
    public virtual (string Maker, string Name, string Version) BoardParts => ("", "", "");

    /// <summary>The maker, the version and the date of the firmware.</summary>
    public virtual (string Maker, string Version, string Date) FirmwareParts => ("", "", "");

    /// <summary>Such as laptop or desktop.</summary>
    public virtual string Case => "";

    /// <summary>On, off or empty.</summary>
    public virtual string SecureBoot => "";

    public virtual DateTime? Installed => null;

    public virtual string Processor => "";

    /// <summary>How many cores the processor has, of which each can run several threads.</summary>
    public virtual int Cores => 0;

    /// <summary>The processor's usual speed in GHz.</summary>
    public virtual double Speed => 0;

    public virtual double SpeedNow() => 0;

    /// <summary>What the processor sits in.</summary>
    public virtual string Socket => "";

    /// <summary>The clock that the processor multiplies, in MHz.</summary>
    public virtual int Bus => 0;

    /// <summary>The processor's caches of each level, in bytes.</summary>
    public virtual (long First, long Second, long Third) Caches => default;

    /// <summary>How busy the processor has been until now: the time that it worked and all of the time, in any unit.</summary>
    public virtual (long Busy, long All)? Work() => null;

    /// <summary>In degrees Celsius.</summary>
    public virtual double? Temperature() => null;

    /// <summary>How many programs wanted the processor over the last 1, 5 and 15 minutes.</summary>
    public virtual string LoadAverage() => "";

    /// <summary>How long it has been on, with the time that it slept.</summary>
    public virtual TimeSpan Up() => TimeSpan.FromMilliseconds(Environment.TickCount64);

    public virtual IReadOnlyList<string> Graphics => [];

    public virtual long GraphicsMemory => 0;

    public virtual long GraphicsMemoryUsed() => 0;

    public virtual string GraphicsDriver => "";

    public virtual int? GraphicsLoad() => null;

    /// <summary>In degrees Celsius.</summary>
    public virtual double? GraphicsTemperature() => null;

    /// <summary>In watts.</summary>
    public virtual double? GraphicsPower() => null;

    /// <summary>How fast the fan turns, such as 40% or 1200 rpm.</summary>
    public virtual string GraphicsFan() => "";

    /// <summary>How fast the graphics work now, in GHz.</summary>
    public virtual double GraphicsSpeed() => 0;

    public virtual (long Total, long Free) Memory() => default;

    /// <summary>What the drive lends when memory runs out: the page file, or swap.</summary>
    public virtual (long Total, long Used) Swap() => default;

    /// <summary>The kind and speed of its memory, such as DDR5, 4800 MT/s.</summary>
    public virtual string MemoryKind => "";

    /// <summary>How many modules it has and how many it can have.</summary>
    public virtual (int Used, int Slots) MemoryModules => default;

    /// <summary>Who made the memory, and what it is called.</summary>
    public virtual string MemoryMaker => "";

    /// <summary>How much memory the main board can take.</summary>
    public virtual long MemoryMost => 0;

    /// <summary>What reads CDs, DVDs and the like.</summary>
    public virtual IReadOnlyList<string> OpticalDrives() => [];

    /// <summary>Its drives by maker and model.</summary>
    public virtual IReadOnlyList<Disk> Disks() => [];

    /// <summary>Where files are: the drives in this computer, each once, that of the system first.</summary>
    public virtual IReadOnlyList<string> Places() => [];

    public virtual (long Free, long Total) Room(string place)
    {
        try
        {
            var drive = new DriveInfo(place);
            return (drive.AvailableFreeSpace, drive.TotalSize);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // It is locked, or there is nothing in it.
            return default;
        }
    }

    /// <summary>What a place is called when it is told to others, without the name of the user.</summary>
    public virtual string PlaceName(string place) => place.TrimEnd('\\');

    /// <summary>Whether a place is only a file on another, so its space is counted there.</summary>
    public virtual bool IsWithinAnother(string place) => false;

    /// <summary>The screens in use with their size in pixels, the main one first where the system tells which it is.</summary>
    public virtual IReadOnlyList<string> Screens() => [];

    /// <summary>The same screens by name.</summary>
    public virtual IReadOnlyList<string> Monitors() => [];

    public virtual string Scale() => "";

    public virtual string Theme() => "";

    /// <summary>On when colors are changed for more contrast.</summary>
    public virtual string Contrast() => "";

    public virtual string Desktop => "";

    public virtual string Audio() => "";

    public virtual string Microphone() => "";

    public virtual Battery? Battery() => null;

    public virtual string PowerPlan() => "";

    /// <summary>How many packages are installed, and with what.</summary>
    public virtual string Packages() => "";

    public virtual bool IsWireless(string network) => false;

    /// <summary>How well Wi-Fi is received, in percent.</summary>
    public virtual int? WirelessSignal() => null;

    /// <summary>UEFI or BIOS.</summary>
    public virtual string BootMode => "";

    /// <summary>The version of the chip that keeps keys, called TPM.</summary>
    public virtual string SecurityChip => "";

    /// <summary>What starts everything else, such as systemd.</summary>
    public virtual string Starter => "";

    /// <summary>What this is a virtual machine of.</summary>
    public virtual string VirtualMachine => VirtualOf(Model);

    /// <summary>How many cores are fast ones and how many save power, on a processor that has both.</summary>
    public virtual (int Fast, int Saving) CoreKinds => default;

    /// <summary>How many threads all programs have, and how many files and the like are open.</summary>
    public virtual (int Threads, int Handles) Running() => default;

    /// <summary>How much all drives read and write now, in bytes a second.</summary>
    public virtual (double Read, double Written)? DriveSpeed() => null;

    /// <summary>On, off, or empty when no screen can.</summary>
    public virtual string Hdr() => "";

    /// <summary>What AppleCat uses of the memory, in bytes.</summary>
    public virtual long OwnMemory() => Environment.WorkingSet;

    /// <summary>The most that it was since the start.</summary>
    public virtual long MostOwnMemory()
    {
        using var own = Process.GetCurrentProcess();
        return own.PeakWorkingSet64;
    }

    /// <summary>Of the screen of a laptop, in percent.</summary>
    public virtual int? Brightness() => null;

    public virtual IReadOnlyList<string> Cameras() => [];

    public virtual IReadOnlyList<string> Bluetooth() => [];

    public virtual IReadOnlyList<string> NeuralProcessors() => [];

    public virtual IReadOnlyList<string> Keyboards() => [];

    public virtual IReadOnlyList<string> Mice() => [];

    public virtual IReadOnlyList<string> Controllers() => [];

    /// <summary>The programs that have a window.</summary>
    public virtual IReadOnlyList<string> OpenPrograms() => [];

    internal static string VirtualOf(string model) => new[]
    {
        ("VMware", "VMware"), ("VirtualBox", "VirtualBox"), ("Parallels", "Parallels"), ("QEMU", "QEMU"), ("KVM", "KVM"), ("Xen", "Xen"), ("Bochs", "Bochs"), ("Microsoft Corporation Virtual Machine", "Hyper-V"),
    }.FirstOrDefault(k => model.Contains(k.Item1, StringComparison.OrdinalIgnoreCase)).Item2 ?? "";

    /// <summary>A maker and a name, without what makers forgot to fill in, and without the maker twice.</summary>
    internal static string Named(string maker, string name)
    {
        static string Known(string text) => text.Trim() is var it && (it.StartsWith("To be filled", StringComparison.OrdinalIgnoreCase)
            || it is "System manufacturer" or "System Product Name" or "Default string" or "Not Applicable" or "None") ? "" : it;
        (maker, name) = (Known(maker), Known(name));
        return name.StartsWith(maker, StringComparison.OrdinalIgnoreCase) ? name : $"{maker} {name}".Trim();
    }
}

/// <param name="Name">Its maker and model.</param>
/// <param name="Kind">Such as NVMe SSD or hard drive.</param>
internal sealed record Disk(string Name, long Size, string Kind);

/// <param name="Left">How long it will last, when it isn't plugged in.</param>
/// <param name="Health">How much of what it could hold when it was new, in percent.</param>
/// <param name="Cycles">How often it was charged.</param>
internal sealed record Battery(int Percent, bool IsCharging, bool IsPluggedIn)
{
    public TimeSpan? Left { get; init; }

    public int? Health { get; init; }

    public int? Cycles { get; init; }

    /// <summary>How much it gives or takes now, in watts.</summary>
    public double? Power { get; init; }

    /// <summary>How much it holds when it is full, in watt-hours.</summary>
    public double? Holds { get; init; }
}
