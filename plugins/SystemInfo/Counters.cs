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

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SystemInfo;

/// <summary>What the Task Manager shows as numbers that go up and down. Each is null when Windows can't tell it.</summary>
/// <param name="Speed">Of the processor, in percent of its usual speed.</param>
/// <param name="PageFile">How much of it is in use, in percent.</param>
/// <param name="Graphics">How busy the graphics are, in percent.</param>
/// <param name="GraphicsMemory">In use, in bytes.</param>
/// <param name="DriveRead">All drives together, in bytes a second.</param>
/// <param name="DriveWritten">The same.</param>
internal sealed record CounterValues(double? Speed, double? PageFile, double? Graphics, double? GraphicsMemory, double? DriveRead, double? DriveWritten)
{
    public static CounterValues None { get; } = new(null, null, null, null, null, null);
}

/// <summary>Reads them all at once, and again only after a moment, since each reading takes one.</summary>
[SupportedOSPlatform("windows")]
internal sealed partial class Counters
{
    private static readonly TimeSpan _fresh = TimeSpan.FromSeconds(2);
    private readonly Lock _reading = new();
    private CounterValues _last = CounterValues.None;
    private long _readAt;

    public CounterValues Read()
    {
        lock (_reading)
        {
            if (_readAt == 0 || TimeProvider.System.GetElapsedTime(_readAt) > _fresh)
            {
                _last = Ask();
                _readAt = TimeProvider.System.GetTimestamp();
            }

            return _last;
        }
    }

    private static CounterValues Ask()
    {
        if (PdhOpenQuery(0, 0, out var query) != 0)
        {
            return CounterValues.None;
        }

        try
        {
            nint Add(string path) => PdhAddEnglishCounter(query, path, 0, out var counter) == 0 ? counter : 0;
            var speed = Add(@"\Processor Information(_Total)\% Processor Performance");
            var file = Add(@"\Paging File(_Total)\% Usage");
            var graphics = Add(@"\GPU Engine(*engtype_3D)\Utilization Percentage");
            var memory = Add(@"\GPU Adapter Memory(*)\Dedicated Usage");

            var read = Add(@"\PhysicalDisk(_Total)\Disk Read Bytes/sec");
            var written = Add(@"\PhysicalDisk(_Total)\Disk Write Bytes/sec");

            // How busy something is shows only between two readings.
            _ = PdhCollectQueryData(query);
            Thread.Sleep(150);
            return PdhCollectQueryData(query) != 0 ? CounterValues.None
                : new(Sum(speed), Sum(file), Sum(graphics), Sum(memory), Sum(read), Sum(written));
        }
        finally
        {
            _ = PdhCloseQuery(query);
        }
    }

    /// <summary>All of a counter added up, such as what each program does with the graphics.</summary>
    private static double? Sum(nint counter)
    {
        const uint AsDouble = 0x200;
        const uint NotCapped = 0x8000;
        uint size = 0;
        if (counter == 0 || PdhGetFormattedCounterArray(counter, AsDouble | NotCapped, ref size, out _, 0) != MoreData)
        {
            return null;
        }

        var items = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(counter, AsDouble | NotCapped, ref size, out var count, items) != 0)
            {
                return null;
            }

            var all = 0.0;
            for (var i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<Item>(items + (i * Marshal.SizeOf<Item>()));
                all += item.Status is 0 or 1 ? item.Value : 0;
            }

            return all;
        }
        finally
        {
            Marshal.FreeHGlobal(items);
        }
    }

    private const uint MoreData = 0x800007D2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Item
    {
        public nint Name;
        public uint Status;
        public double Value;
    }

    [LibraryImport("pdh", EntryPoint = "PdhOpenQueryW")]
    private static partial uint PdhOpenQuery(nint source, nint data, out nint query);

    [LibraryImport("pdh", EntryPoint = "PdhAddEnglishCounterW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PdhAddEnglishCounter(nint query, string path, nint data, out nint counter);

    [LibraryImport("pdh")]
    private static partial uint PdhCollectQueryData(nint query);

    [LibraryImport("pdh", EntryPoint = "PdhGetFormattedCounterArrayW")]
    private static partial uint PdhGetFormattedCounterArray(nint counter, uint format, ref uint size, out uint count, nint items);

    [LibraryImport("pdh")]
    private static partial uint PdhCloseQuery(nint query);
}
