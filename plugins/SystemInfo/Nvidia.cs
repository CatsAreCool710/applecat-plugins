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
    /// <summary>The library and the first card. They are looked for when something is asked for the first time.</summary>
    private readonly Lent<(nint Library, nint Card)> _its = new(Find, LetGo);

    /// <summary>Null on a computer without such a card or without its driver.</summary>
    private static (nint Library, nint Card)? Find()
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
                return (library, card);
            }

            _ = Of<Start>(library, "nvmlShutdown")?.Invoke();
        }

        NativeLibrary.Free(library);
        return null;
    }

    private static void LetGo((nint Library, nint Card) its)
    {
        _ = Of<Start>(its.Library, "nvmlShutdown")?.Invoke();
        NativeLibrary.Free(its.Library);
    }

    /// <summary>In degrees Celsius.</summary>
    public double? Temperature => One("nvmlDeviceGetTemperature", 0);

    /// <summary>In watts.</summary>
    public double? Power => Simple("nvmlDeviceGetPowerUsage") / 1000.0;

    /// <summary>In percent of the fastest.</summary>
    public int? Fan => (int?)Simple("nvmlDeviceGetFanSpeed");

    /// <summary>In GHz.</summary>
    public double? Speed => One("nvmlDeviceGetClockInfo", 0) / 1000;

    /// <summary>How busy it is, in percent.</summary>
    public int? Load => _its.Ask(i => Of<Pair>(i.Library, "nvmlDeviceGetUtilizationRates") is { } ask && ask(i.Card, out var both) == 0 ? (int?)both.First : null);

    public (long Total, long Used) Memory => _its.Ask(i => Of<Sizes>(i.Library, "nvmlDeviceGetMemoryInfo") is { } ask && ask(i.Card, out var sizes) == 0 ? ((long)sizes.Total, (long)sizes.Used) : default);

    private uint? Simple(string name) => _its.Ask(i => Of<Number>(i.Library, name) is { } ask && ask(i.Card, out var number) == 0 ? (uint?)number : null);

    private double? One(string name, uint kind) => _its.Ask(i => Of<NumberOf>(i.Library, name) is { } ask && ask(i.Card, kind, out var number) == 0 ? (double?)number : null);

    private static T? Of<T>(nint library, string name)
        where T : Delegate => NativeLibrary.TryGetExport(library, name, out var at) ? Marshal.GetDelegateForFunctionPointer<T>(at) : null;

    public void Dispose() => _its.Dispose();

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
