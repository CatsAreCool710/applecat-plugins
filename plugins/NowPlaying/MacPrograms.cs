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
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace NowPlaying;

/// <summary>
/// Asks the programs that are running with Apple events, for which macOS asks the user once for each
/// program. An event goes to a process and not to a name, so it never starts a program.
/// </summary>
internal sealed partial class MacPrograms : IMacPrograms
{
    private const string Services = "/System/Library/Frameworks/CoreServices.framework/CoreServices";
    private const string Sound = "/System/Library/Frameworks/CoreAudio.framework/CoreAudio";
    private const string Graphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    /// <summary>In sixtieths of a second. A program that is busy isn't waited for longer.</summary>
    private const nint Patience = 30;

    private const int WaitsForReply = 0x3;
    private const int NeverInteracts = 0x10;
    private const int NeverAsksTheUser = 0x20000;

    private const int Refused = -1743;
    private const int WouldAsk = -1744;

    public IReadOnlyList<MacProgram> Running(IReadOnlyCollection<string> names)
    {
        var found = new List<MacProgram>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                // Only an app, and not something else that happens to have its name.
                var name = Path.GetFileName(PathOf(process.Id));
                if (names.Contains(name) && PathOf(process.Id).EndsWith($".app/Contents/MacOS/{name}", StringComparison.Ordinal))
                {
                    found.Add(new(process.Id, name));
                }
            }
        }

        return found;
    }

    private static string PathOf(int process)
    {
        var text = new byte[4096];
        var length = proc_pidpath(process, text, text.Length);
        return length > 0 ? Encoding.UTF8.GetString(text, 0, length) : "";
    }

    public DateTimeOffset? StartedAt(MacProgram program)
    {
        // What the system knows of a process, with the seconds and their millionths near the end. .NET counts from now
        // instead, and leaves out the time that the Mac slept.
        const int About = 3;
        const int Seconds = 120;
        var its = new byte[136];
        return proc_pidinfo(program.Id, About, 0, its, its.Length) == its.Length && BinaryPrimitives.ReadInt64LittleEndian(its.AsSpan(Seconds)) is > 0 and var seconds
            ? DateTimeOffset.FromUnixTimeSeconds(seconds).AddMicroseconds(BinaryPrimitives.ReadInt64LittleEndian(its.AsSpan(Seconds + sizeof(long)))) : null;
    }

    // ---- Apple events.

    public MacConsent ConsentOf(MacProgram program, bool asks)
    {
        if (AECreateDesc(Code("kpid"), program.Id, sizeof(int), out var address) != 0)
        {
            return MacConsent.None;
        }

        try
        {
            return AEDeterminePermissionToAutomateTarget(address, Code("****"), Code("****"), asks) switch
            {
                0 => MacConsent.Given,
                Refused => MacConsent.Refused,
                WouldAsk => MacConsent.Unknown,
                _ => MacConsent.None,
            };
        }
        finally
        {
            _ = AEDisposeDesc(ref address);
        }
    }

    public object? Ask(MacProgram program, string what) => Send(program, "coregetd", $"'----':{MacWords.Of(what)}") is (true, var answer) ? answer : null;

    public bool Tell(MacProgram program, string deed, string with = "") => Send(program, deed, with.Length > 0 ? $"'----':{MacWords.Of(with)}" : "").IsDone;

    public bool Change(MacProgram program, string what, object to) => Send(program, "coresetd", $"'----':{MacWords.Of(what)}, 'data':{MacWords.Value(to)}").IsDone;

    private static (bool IsDone, object? Answer) Send(MacProgram program, string deed, string with)
    {
        if (AEBuildAppleEvent(Code(deed[..4]), Code(deed[4..]), Code("kpid"), program.Id, sizeof(int), -1, 0, out var question, 0, with) != 0)
        {
            return default;
        }

        Desc answer = default;
        try
        {
            if (AESendMessage(question, out answer, WaitsForReply | NeverInteracts | NeverAsksTheUser, Patience) != 0)
            {
                return default;
            }

            if (AEGetParamDesc(answer, Code("errn"), Code("long"), out var error) == 0)
            {
                var number = Read(ref error);
                if (number is not 0L)
                {
                    return default;
                }
            }

            return AEGetParamDesc(answer, Code("----"), Code("****"), out var its) == 0 ? (true, Read(ref its)) : (true, null);
        }
        finally
        {
            _ = AEDisposeDesc(ref question);
            _ = AEDisposeDesc(ref answer);
        }
    }

    /// <summary>What a description holds, which is given back to the system after that.</summary>
    private static object? Read(ref Desc its)
    {
        try
        {
            switch (Text(its.Kind))
            {
                case "list":
                    var all = new List<object?>();
                    _ = AECountItems(its, out var count);
                    for (nint at = 1; at <= count; at++)
                    {
                        all.Add(AEGetNthDesc(its, at, Code("****"), out _, out var one) == 0 ? Read(ref one) : null);
                    }

                    return all;
                case "true":
                    return true;
                case "fals":
                    return false;
                case "bool":
                    return Data(its) is [not 0, ..];
                case "enum":
                    return Data(its) is { Length: 4 } code ? new MacCode(Text(BinaryPrimitives.ReadUInt32LittleEndian(code))) : null;
                case "utxt":
                    return Encoding.Unicode.GetString(Data(its));
                case "utf8":
                    return Encoding.UTF8.GetString(Data(its));
                case "null" or "type":
                    // A missing value.
                    return null;
                case "shor" or "long" or "comp" or "magn" or "ucom" or "ushr":
                    return As(its, "comp") is { Length: 8 } number ? BinaryPrimitives.ReadInt64LittleEndian(number) : null;
                case "sing" or "doub" or "ldbl":
                    return As(its, "doub") is { Length: 8 } real ? BinaryPrimitives.ReadDoubleLittleEndian(real) : null;
                default:
                    return As(its, "utxt") is { Length: > 0 } text ? Encoding.Unicode.GetString(text) : null;
            }
        }
        finally
        {
            _ = AEDisposeDesc(ref its);
        }
    }

    private static byte[] As(in Desc its, string kind)
    {
        if (AECoerceDesc(its, Code(kind), out var other) != 0)
        {
            return [];
        }

        var data = Data(other);
        _ = AEDisposeDesc(ref other);
        return data;
    }

    private static byte[] Data(in Desc its)
    {
        var data = new byte[AEGetDescDataSize(its)];
        return AEGetDescData(its, data, data.Length) == 0 ? data : [];
    }

    /// <summary>For tests: what a program would answer with this, as this reads it.</summary>
    internal static object? Read(string written) => AEBuildDesc(out var its, 0, written) == 0 ? Read(ref its) : throw new FormatException(written);

    /// <summary>For tests: how the system itself writes what was written here.</summary>
    internal static string Printed(string written)
    {
        if (AEBuildDesc(out var its, 0, written) != 0 || AEPrintDescToHandle(its, out var text) != 0)
        {
            throw new FormatException(written);
        }

        _ = AEDisposeDesc(ref its);
        var printed = Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(text))!;
        DisposeHandle(text);
        return printed;
    }

    private static uint Code(string text) => ((uint)text[0] << 24) | ((uint)text[1] << 16) | ((uint)text[2] << 8) | text[3];

    private static string Text(uint code) => string.Create(4, code, static (text, code) =>
    {
        for (var at = 0; at < 4; at++)
        {
            text[at] = (char)(byte)(code >> (24 - (8 * at)));
        }
    });

    // ---- Sound and windows.

    public IReadOnlyList<MacProgram> Heard(IReadOnlyList<MacProgram> of)
    {
        var paths = Numbers(1, "prs#").Where(p => Numbers(p, "piro") is [not 0, ..]).Select(p => Numbers(p, "ppid") is [var id, ..] ? PathOf((int)id) : "").Where(p => p.Length > 0).ToList();

        // Browsers play in a helper, which is within the app.
        return [.. of.Where(p => PathOf(p.Id) is var its && its.IndexOf(".app/", StringComparison.Ordinal) is > 0 and var end && paths.Exists(h => h.StartsWith(its[..(end + 5)], StringComparison.Ordinal)))];
    }

    /// <summary>A property of something in the sound system, which is one number or several.</summary>
    private static uint[] Numbers(uint of, string name)
    {
        var where = new Property(Code(name), Code("glob"), 0);
        if (AudioObjectGetPropertyDataSize(of, where, 0, 0, out var size) != 0)
        {
            return [];
        }

        var all = new uint[size / sizeof(uint)];
        return AudioObjectGetPropertyData(of, where, 0, 0, ref size, all) == 0 ? all[..(int)(size / sizeof(uint))] : [];
    }

    public IReadOnlyList<MacProgram> InFront(IReadOnlyList<MacProgram> of)
    {
        // The windows from front to back. Their names would need a permission, but whose they are doesn't.
        const uint OnScreen = 1;
        const uint NotTheDesktop = 16;
        var order = new List<int>();
        var windows = CGWindowListCopyWindowInfo(OnScreen | NotTheDesktop, 0);
        if (windows != 0)
        {
            using var owner = new CoreText("kCGWindowOwnerPID");
            using var layer = new CoreText("kCGWindowLayer");
            for (nint at = 0; at < CFArrayGetCount(windows); at++)
            {
                // A small video above all windows isn't in the usual layer, and doesn't tell what was used last.
                var window = CFArrayGetValueAtIndex(windows, at);
                if (Number(window, layer) == 0 && Number(window, owner) is { } id)
                {
                    order.Add(id);
                }
            }

            CFRelease(windows);
        }

        return [.. order.Distinct().Select(id => of.FirstOrDefault(p => p.Id == id)).OfType<MacProgram>()];
    }

    private static int? Number(nint window, CoreText name) => CFDictionaryGetValue(window, name.Its) is not 0 and var its && CFNumberGetValue(its, 3, out var number) ? number : null;

    /// <summary>A text for the system, given back when done.</summary>
    internal readonly struct CoreText(string text) : IDisposable
    {
        public nint Its { get; } = CFStringCreateWithCString(0, text, 0x08000100);

        public void Dispose() => CFRelease(Its);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct Desc
    {
        public uint Kind;
        public nint Handle;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Property(uint name, uint scope, uint element)
    {
        public readonly uint Name = name;
        public readonly uint Scope = scope;
        public readonly uint Element = element;
    }

    [LibraryImport("/usr/lib/libproc.dylib")]
    private static partial int proc_pidpath(int process, [Out] byte[] path, int size);

    [LibraryImport("/usr/lib/libproc.dylib")]
    private static partial int proc_pidinfo(int process, int what, ulong argument, [Out] byte[] its, int size);

    [LibraryImport(Services)]
    private static partial short AECreateDesc(uint kind, in int data, nint size, out Desc made);

    [LibraryImport(Services)]
    private static partial short AEDisposeDesc(ref Desc its);

    [LibraryImport(Services)]
    private static partial int AEDeterminePermissionToAutomateTarget(in Desc target, uint kind, uint deed, [MarshalAs(UnmanagedType.U1)] bool asks);

    [LibraryImport(Services, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int AEBuildAppleEvent(uint kind, uint deed, uint addressKind, in int address, nint size, short id, int transaction, out Desc made, nint error, string with);

    [LibraryImport(Services, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int AEBuildDesc(out Desc made, nint error, string written);

    [LibraryImport(Services)]
    private static partial int AESendMessage(in Desc question, out Desc answer, int how, nint patience);

    [LibraryImport(Services)]
    private static partial short AEGetParamDesc(in Desc of, uint name, uint kind, out Desc its);

    [LibraryImport(Services)]
    private static partial short AEGetNthDesc(in Desc of, nint at, uint kind, out uint name, out Desc its);

    [LibraryImport(Services)]
    private static partial short AECountItems(in Desc of, out nint count);

    [LibraryImport(Services)]
    private static partial short AECoerceDesc(in Desc its, uint kind, out Desc other);

    [LibraryImport(Services)]
    private static partial nint AEGetDescDataSize(in Desc its);

    [LibraryImport(Services)]
    private static partial short AEGetDescData(in Desc its, [Out] byte[] data, nint size);

    [LibraryImport(Services)]
    private static partial int AEPrintDescToHandle(in Desc its, out nint text);

    [LibraryImport(Services)]
    private static partial void DisposeHandle(nint handle);

    [LibraryImport(Sound)]
    private static partial int AudioObjectGetPropertyDataSize(uint of, in Property what, uint qualifierSize, nint qualifier, out uint size);

    [LibraryImport(Sound)]
    private static partial int AudioObjectGetPropertyData(uint of, in Property what, uint qualifierSize, nint qualifier, ref uint size, [Out] uint[] data);

    [LibraryImport(Graphics)]
    private static partial nint CGWindowListCopyWindowInfo(uint which, uint from);

    [LibraryImport(Foundation, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint CFStringCreateWithCString(nint allocator, string text, uint encoding);

    [LibraryImport(Foundation)]
    private static partial nint CFArrayGetCount(nint array);

    [LibraryImport(Foundation)]
    private static partial nint CFArrayGetValueAtIndex(nint array, nint at);

    [LibraryImport(Foundation)]
    private static partial nint CFDictionaryGetValue(nint dictionary, nint key);

    [LibraryImport(Foundation)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool CFNumberGetValue(nint number, nint kind, out int value);

    [LibraryImport(Foundation)]
    private static partial void CFRelease(nint its);
}
