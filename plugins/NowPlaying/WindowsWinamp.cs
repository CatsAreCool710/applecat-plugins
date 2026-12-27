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

namespace NowPlaying;

/// <summary>Winamp and WACUP answer other programs that ask their window, and know far more than its title says.</summary>
internal static partial class WindowsWinamp
{
    private const uint Question = 0x400;

    public static Playing Complete(Playing its, nint window, uint process)
    {
        var state = Ask(window, 0, 104);
        if (state is null)
        {
            return its;
        }

        var (rate, exact) = (Ask(window, 0, 126) ?? 0, Ask(window, 5, 126) ?? 0);
        var length = TimeSpan.FromSeconds(Math.Max(0, Ask(window, 1, 105) ?? 0));
        var place = Ask(window, 0, 125) ?? -1;
        return its with
        {
            IsPlaying = state == 1,
            Position = TimeSpan.FromMilliseconds(Math.Max(0, Ask(window, 0, 105) ?? 0)),
            Length = length,
            SampleRate = exact > 1000 ? exact : rate is > 0 and < 1000 ? rate * 1000 : rate,
            Bitrate = Math.Max(0, Ask(window, 1, 126) ?? 0),
            Channels = Math.Max(0, Ask(window, 2, 126) ?? 0),
            Place = place + 1,
            ListLength = Math.Max(0, Ask(window, 0, 124) ?? 0),
            IsShuffled = Ask(window, 0, 250) == 1,
            Repeat = Ask(window, 0, 251) == 1 ? "repeat all" : "",
            File = place >= 0 && Send(window, place, 214) is { } at and > 0 ? Text(process, at) : "",
        };
    }

    /// <summary>Of its many windows, only one tells its version.</summary>
    public static bool IsMain(nint window) => Ask(window, 0, 0) is > 0;

    internal static int? Ask(nint window, nint value, nint what) => (int?)Send(window, value, what);

    /// <summary>One that hangs is asked no longer than this.</summary>
    private static nint? Send(nint window, nint value, nint what)
    {
        const uint NotHung = 2;
        return SendMessageTimeout(window, Question, value, what, NotHung, 50, out var answer) != 0 ? answer : null;
    }

    /// <summary>The name of the file, which it only says where to find in its own memory.</summary>
    private static string Text(uint process, nint at)
    {
        const uint MayRead = 0x10;
        var program = OpenProcess(MayRead, false, process);
        if (program == 0)
        {
            return "";
        }

        try
        {
            // In parts, since what follows the name may not be readable.
            var text = new System.Text.StringBuilder();
            var bytes = new byte[128];
            while (text.Length < 2048 && ReadProcessMemory(program, at + (text.Length * 2), bytes, bytes.Length, out var read) && read == bytes.Length)
            {
                var part = MemoryMarshal.Cast<byte, char>(bytes);
                var end = part.IndexOf('\0');
                text.Append(end < 0 ? part : part[..end]);
                if (end >= 0)
                {
                    return Path.IsPathFullyQualified(text.ToString()) ? text.ToString() : "";
                }
            }

            return "";
        }
        finally
        {
            CloseHandle(program);
        }
    }

    [LibraryImport("user32", EntryPoint = "SendMessageTimeoutW")]
    private static partial nint SendMessageTimeout(nint window, uint message, nint value, nint what, uint flags, uint patience, out nint answer);

    [LibraryImport("kernel32")]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherits, uint process);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ReadProcessMemory(nint process, nint at, [Out] byte[] text, nint size, out nint read);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
