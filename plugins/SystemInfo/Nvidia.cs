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

internal interface INvidia : IDisposable
{
    string Name { get; }
    (long Total, long Used) Memory { get; }
    double? Temperature { get; }
    double? Speed { get; }
    double? Power { get; }
    int? Load { get; }
    int? Fan { get; }
}

/// <summary>What NVIDIA's driver tells about one card, through the library that comes with it.</summary>
internal sealed class Nvidia(bool largest = false) : INvidia
{
    private readonly Lent<(nint Library, nint Card)> _its = new(() => Find(largest), LetGo);

    public string Name => _its.Ask(i =>
    {
        var text = new byte[128];
        return Of<ReadName>(i.Library, "nvmlDeviceGetName") is { } read && read(i.Card, text, (uint)text.Length) == 0
            ? System.Text.Encoding.UTF8.GetString(text).TrimEnd('\0') : "NVIDIA";
    }) ?? "";

    /// <summary>Null on a computer without such a card or without its driver.</summary>
    private static (nint Library, nint Card)? Find(bool largest)
    {
        // Only from where the driver puts it.
        if (!NativeLibrary.TryLoad(OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "nvml.dll") : "libnvidia-ml.so.1", out var library))
        {
            return null;
        }

        if (Of<Start>(library, "nvmlInit_v2") is { } start && start() == 0)
        {
            if (Of<Card>(library, "nvmlDeviceGetHandleByIndex_v2") is { } at)
            {
                var count = largest && Of<Count>(library, "nvmlDeviceGetCount_v2") is { } howMany && howMany(out var all) == 0 ? all : 1U;
                var memory = Of<Sizes>(library, "nvmlDeviceGetMemoryInfo");
                var card = Largest(count, n => at(n, out var found) == 0 ? found : 0,
                    c => memory is not null && memory(c, out var sizes) == 0 ? sizes.Total : 0);
                if (card != 0)
                {
                    return (library, card);
                }
            }

            _ = Of<Start>(library, "nvmlShutdown")?.Invoke();
        }

        NativeLibrary.Free(library);
        return null;
    }

    internal static nint Largest(uint count, Func<uint, nint> at, Func<nint, ulong> memory)
    {
        nint chosen = 0;
        ulong most = 0;
        for (uint n = 0; n < count; n++)
        {
            var card = at(n);
            if (card != 0)
            {
                var size = count > 1 ? memory(card) : 0;
                if (chosen == 0 || size > most)
                {
                    (chosen, most) = (card, size);
                }
            }
        }

        return chosen;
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
    private delegate int Count(out uint count);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ReadName(nint card, [Out] byte[] name, uint length);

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
