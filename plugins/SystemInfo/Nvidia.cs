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

namespace SystemInfo;

/// <summary>What NVIDIA's own driver tells about the first of its cards, through the library that comes with it.</summary>
internal sealed class Nvidia : IDisposable
{
    private readonly nint _library;
    private readonly nint _card;

    private Nvidia(nint library, nint card) => (_library, _card) = (library, card);

    /// <summary>Null on a computer without such a card or without its driver.</summary>
    public static Nvidia? Find()
    {
        // Only from where the driver puts it.
        if (!NativeLibrary.TryLoad(OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "nvml.dll") : "libnvidia-ml.so.1", out var library))
        {
            return null;
        }

        if (Of<Start>(library, "nvmlInit_v2") is { } start && start() == 0)
        {
            if (Of<Card>(library, "nvmlDeviceGetHandleByIndex_v2") is { } first && first(0, out var card) == 0)
            {
                return new(library, card);
            }

            _ = Of<Start>(library, "nvmlShutdown")?.Invoke();
        }

        NativeLibrary.Free(library);
        return null;
    }

    /// <summary>In degrees Celsius.</summary>
    public double? Temperature => One("nvmlDeviceGetTemperature", 0);

    /// <summary>In watts.</summary>
    public double? Power => Of<Number>(_library, "nvmlDeviceGetPowerUsage") is { } ask && ask(_card, out var milliwatts) == 0 ? milliwatts / 1000.0 : null;

    /// <summary>In percent of the fastest.</summary>
    public int? Fan => Of<Number>(_library, "nvmlDeviceGetFanSpeed") is { } ask && ask(_card, out var speed) == 0 ? (int)speed : null;

    /// <summary>In GHz.</summary>
    public double? Speed => One("nvmlDeviceGetClockInfo", 0) / 1000;

    /// <summary>How busy it is, in percent.</summary>
    public int? Load => Of<Pair>(_library, "nvmlDeviceGetUtilizationRates") is { } ask && ask(_card, out var both) == 0 ? (int)both.First : null;

    public (long Total, long Used) Memory => Of<Sizes>(_library, "nvmlDeviceGetMemoryInfo") is { } ask && ask(_card, out var sizes) == 0 ? ((long)sizes.Total, (long)sizes.Used) : default;

    private double? One(string name, uint kind) => Of<NumberOf>(_library, name) is { } ask && ask(_card, kind, out var number) == 0 ? number : null;

    private static T? Of<T>(nint library, string name)
        where T : Delegate => NativeLibrary.TryGetExport(library, name, out var at) ? Marshal.GetDelegateForFunctionPointer<T>(at) : null;

    public void Dispose()
    {
        _ = Of<Start>(_library, "nvmlShutdown")?.Invoke();
        NativeLibrary.Free(_library);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Start();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Card(uint number, out nint card);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Number(nint card, out uint number);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NumberOf(nint card, uint kind, out uint number);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Pair(nint card, out (uint First, uint Second) both);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Sizes(nint card, out MemorySizes sizes);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemorySizes
    {
        public ulong Total;
        public ulong Free;
        public ulong Used;
    }
}
