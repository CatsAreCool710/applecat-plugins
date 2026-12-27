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
using System.Runtime.InteropServices;

namespace NowPlaying;

/// <summary>
/// Many apps show web pages with a part of Edge, which tells Windows its own name when it plays
/// something. This finds the app that it belongs to.
/// </summary>
internal static partial class WindowsHosts
{
    private const string Part = "msedgewebview2";

    /// <summary>What a player calls itself is only the name of that part.</summary>
    public static bool IsPart(string id) => id.Contains(Part, StringComparison.OrdinalIgnoreCase);

    /// <summary>The app whose page plays something, or empty when that can't be told.</summary>
    public static string Playing()
    {
        var all = Programs();
        var heard = WindowsSound.Heard(all.Where(p => IsPart(p.Value.Name)).Select(p => p.Key));
        var active = heard.Where(h => h.Value).Select(h => h.Key).ToList();
        return Choose(all, active.Count > 0 ? active : [.. heard.Keys]) is { } host ? NameOf(host, all[host].Name) : "";
    }

    /// <summary>The app that a program with this number belongs to. That is itself, unless it is a part.</summary>
    public static string Of(uint id)
    {
        var all = Programs();
        return HostOf(all, id) is { } host ? NameOf(host, all[host].Name) : "";
    }

    /// <summary>The app that all of them belong to. With several apps nobody can say which one it is.</summary>
    internal static uint? Choose(IReadOnlyDictionary<uint, (string Name, uint Parent)> all, IEnumerable<uint> parts) =>
        parts.Select(p => HostOf(all, p)).OfType<uint>().Distinct().Take(2).ToList() is [var one] ? one : null;

    internal static uint? HostOf(IReadOnlyDictionary<uint, (string Name, uint Parent)> all, uint id)
    {
        // A number is used again after its program is gone, so this could go round in circles.
        for (var steps = 0; steps < 10 && all.TryGetValue(id, out var program); steps++)
        {
            if (!IsPart(program.Name))
            {
                return id;
            }

            id = program.Parent;
        }

        return null;
    }

    /// <summary>What the app says it is called. Its file can have a name such as App.Root.</summary>
    private static string NameOf(uint id, string file)
    {
        try
        {
            using var process = Process.GetProcessById((int)id);
            if (process.MainModule?.FileVersionInfo is { } about)
            {
                var name = new[] { about.ProductName, about.FileDescription }.Select(n => (n ?? "").Trim()).FirstOrDefault(n => n.Length is > 0 and <= 40 && !n.StartsWith("Microsoft\u00AE", StringComparison.Ordinal));
                if (name is not null)
                {
                    return WindowTitles.Players.GetValueOrDefault(name, name);
                }
            }
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // It was closed just now, or runs as an administrator.
        }

        return WindowsNames.Of(file);
    }

    private static Dictionary<uint, (string Name, uint Parent)> Programs()
    {
        const uint Processes = 2;
        var all = new Dictionary<uint, (string, uint)>();
        var list = CreateToolhelp32Snapshot(Processes, 0);
        if (list == -1)
        {
            return all;
        }

        try
        {
            var entry = new Entry { Size = (uint)Marshal.SizeOf<Entry>() };
            for (var isThere = Process32FirstW(list, ref entry); isThere; isThere = Process32NextW(list, ref entry))
            {
                all[entry.Id] = (entry.File, entry.Parent);
            }
        }
        finally
        {
            _ = CloseHandle(list);
        }

        return all;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Entry
    {
        public uint Size;
        public uint Usage;
        public uint Id;
        public nuint Heap;
        public uint Module;
        public uint Threads;
        public uint Parent;
        public int Priority;
        public uint Flags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string File;
    }

    [DllImport("kernel32")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint CreateToolhelp32Snapshot(uint what, uint process);

    [DllImport("kernel32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32FirstW(nint list, ref Entry entry);

    [DllImport("kernel32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32NextW(nint list, ref Entry entry);

    [DllImport("kernel32")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(nint handle);
}
