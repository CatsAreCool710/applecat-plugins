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

using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace SystemInfo;

/// <summary>What the firmware says about the processor and the memory, in the format that SMBIOS has for it.</summary>
internal sealed record Firmware(int Cores, string MemoryKind, int Modules, int Slots)
{
    public static Firmware Nothing { get; } = new(0, "", 0, 0);

    /// <summary>What the processor sits in, such as LGA1700.</summary>
    public string Socket { get; init; } = "";

    /// <summary>The clock that the processor multiplies, in MHz.</summary>
    public int Bus { get; init; }

    /// <summary>How much memory the main board can take.</summary>
    public long MemoryMost { get; init; }

    /// <summary>Who made the memory, and what it is called.</summary>
    public string MemoryMaker { get; init; } = "";

    /// <summary>The number that stands for a laptop, a tower and so on.</summary>
    public int Case { get; init; }

    public static Firmware Read(ReadOnlySpan<byte> table)
    {
        var (cores, modules, slots) = (0, 0, 0);
        var kinds = new List<string>();
        var makers = new List<string>();
        var (socket, bus, most, kindOfCase) = ("", 0, 0L, 0);
        while (table.Length >= 4 && table[1] >= 4 && table[1] <= table.Length)
        {
            var one = table[..table[1]];
            var texts = table[one.Length..];
            switch (one[0])
            {
                case 4 when one.Length > 0x23 && (one[0x18] & 0x40) != 0:
                    cores += one[0x23] == 0xFF && one.Length > 0x2B ? Word(one, 0x2A) : one[0x23];
                    socket = socket.Length > 0 ? socket : TextOf(texts, one[0x04]);
                    bus = bus > 0 ? bus : Word(one, 0x12);
                    break;
                case 3 when one.Length > 0x05 && kindOfCase == 0:
                    kindOfCase = one[0x05] & 0x7F;
                    break;

                // For the system's memory, and not that of the graphics.
                case 16 when one.Length > 0x0E && one[0x05] == 3:
                    var size = BinaryPrimitives.ReadUInt32LittleEndian(one[0x07..]);
                    most += size != 0x80000000 ? size * 1024L : one.Length > 0x16 ? BinaryPrimitives.ReadInt64LittleEndian(one[0x0F..]) : 0;
                    break;
                case 17 when one.Length > 0x16:
                    slots++;
                    if (Word(one, 0x0C) != 0)
                    {
                        modules++;
                        var speed = Word(one, 0x20) is > 0 and < 0xFFFF and var now ? now : Word(one, 0x15);
                        var kind = _kinds.GetValueOrDefault(one[0x12], "");
                        kinds.Add(string.Join(", ", new[] { kind, speed is > 0 and < 0xFFFF ? speed.ToString(CultureInfo.InvariantCulture) + " MT/s" : "" }.Where(p => p.Length > 0)));
                        makers.Add(one.Length > 0x1A ? Computer.Named(TextOf(texts, one[0x17]), TextOf(texts, one[0x1A])) : "");
                    }

                    break;
            }

            // Its texts follow, and an empty one ends them.
            var end = table[one.Length..].IndexOf("\0\0"u8);
            if (end < 0)
            {
                break;
            }

            table = table[(one.Length + end + 2)..];
        }

        return new(cores, string.Join(" and ", kinds.Where(k => k.Length > 0).Distinct()), modules, slots)
        {
            Socket = socket,
            Bus = bus,
            MemoryMost = most,
            MemoryMaker = string.Join(" and ", makers.Where(m => m.Length > 0 && !m.StartsWith("Unknown", StringComparison.OrdinalIgnoreCase)).Distinct()),
            Case = kindOfCase,
        };
    }

    /// <summary>One of the texts that follow, which are counted from 1.</summary>
    private static string TextOf(ReadOnlySpan<byte> texts, int number)
    {
        for (; number > 0 && texts.Length > 0 && texts[0] != 0; number--)
        {
            var end = texts.IndexOf((byte)0);
            if (end < 0)
            {
                break;
            }

            if (number == 1)
            {
                return Encoding.Latin1.GetString(texts[..end]).Trim();
            }

            texts = texts[(end + 1)..];
        }

        return "";
    }

    /// <summary>What kind of computer a number for the case stands for, or nothing for those that say little.</summary>
    public static string CaseOf(int number) => number switch
    {
        3 or 4 or 5 or 6 or 7 or 15 or 16 => "desktop",
        8 or 9 or 10 or 14 => "laptop",
        11 => "handheld",
        13 => "all-in-one",
        17 or 23 or 28 => "server",
        30 => "tablet",
        31 or 32 => "convertible laptop",
        35 => "mini PC",
        36 => "stick PC",
        _ => "",
    };

    private static int Word(ReadOnlySpan<byte> one, int at) => one.Length >= at + 2 ? BinaryPrimitives.ReadUInt16LittleEndian(one[at..]) : 0;

    private static readonly Dictionary<byte, string> _kinds = new()
    {
        [0x12] = "DDR",
        [0x13] = "DDR2",
        [0x18] = "DDR3",
        [0x1A] = "DDR4",
        [0x1B] = "LPDDR",
        [0x1C] = "LPDDR2",
        [0x1D] = "LPDDR3",
        [0x1E] = "LPDDR4",
        [0x20] = "HBM",
        [0x21] = "HBM2",
        [0x22] = "DDR5",
        [0x23] = "LPDDR5",
    };
}

/// <summary>What a screen says about itself, in the format that is called EDID.</summary>
/// <param name="Name">Its model, or empty.</param>
/// <param name="Inches">From corner to corner, or 0.</param>
internal sealed record ScreenFacts(string Name, double Inches, int Width, int Height, int Rate)
{
    public static ScreenFacts? Read(ReadOnlySpan<byte> edid)
    {
        if (edid.Length < 128 || !edid[..8].SequenceEqual((ReadOnlySpan<byte>)[0, 255, 255, 255, 255, 255, 255, 0]))
        {
            return null;
        }

        var name = "";
        var (width, height, rate, inches) = (0, 0, 0, Math.Sqrt((edid[21] * edid[21]) + (edid[22] * edid[22])) / 2.54);
        for (var at = 54; at <= 108; at += 18)
        {
            var part = edid.Slice(at, 18);
            var clock = BinaryPrimitives.ReadUInt16LittleEndian(part);
            if (clock == 0 && part[3] == 0xFC)
            {
                name = Encoding.Latin1.GetString(part[5..]).Split('\n')[0].Trim();
            }
            else if (clock != 0 && width == 0)
            {
                // The first is what it likes best.
                width = part[2] | ((part[4] & 0xF0) << 4);
                height = part[5] | ((part[7] & 0xF0) << 4);
                var all = (width + (part[3] | ((part[4] & 0x0F) << 8))) * (height + (part[6] | ((part[7] & 0x0F) << 8)));
                rate = all == 0 ? 0 : (int)Math.Round(clock * 10_000.0 / all);
                var (wide, tall) = (part[12] | ((part[14] & 0xF0) << 4), part[13] | ((part[14] & 0x0F) << 8));
                inches = wide > 0 && tall > 0 ? Math.Sqrt((wide * wide) + (tall * tall)) / 25.4 : inches;
            }
        }

        return new(name, inches, width, height, rate);
    }

    /// <summary>Such as "DELL U2723QE, 27 inch". The screen of a laptop mostly has no name.</summary>
    public override string ToString()
    {
        var size = Inches >= 1 ? Inches.ToString("0.#", CultureInfo.InvariantCulture) + " inch" : "";
        return Name.Length > 0 ? size.Length > 0 ? $"{Name}, {size}" : Name : size.Length > 0 ? $"{size} screen" : "";
    }
}
