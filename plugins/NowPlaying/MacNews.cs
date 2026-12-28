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

using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Xml;
using System.Xml.Linq;

namespace NowPlaying;

/// <summary>
/// Music and Spotify announce to every program when a track begins, is paused or ends. That needs no
/// permission. What played before this began to listen isn't known from it, though.
/// </summary>
internal sealed partial class MacNews : IDisposable
{
    private const string Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    /// <summary>Also while another program is in front.</summary>
    private const nint AtOnce = 4;

    private const nint AsXml = 100;

    /// <summary>What each announces it as, and the program.</summary>
    private readonly Dictionary<string, string> _names;

    private readonly ConcurrentDictionary<string, (Playing Its, DateTimeOffset At)> _last = new(StringComparer.Ordinal);

    /// <summary>The system calls this for as long as it listens, so it is kept.</summary>
    private readonly Heard _heard;

    /// <summary>What the system knows this one by. Another plugin in the same program can listen too, and each ends only its own.</summary>
    internal nint Observer { get; }
    private readonly nint _center;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Heard(nint center, nint observer, nint name, nint sender, nint about);

    public MacNews()
        : this(new(StringComparer.Ordinal) { ["com.apple.Music.playerInfo"] = "Music", ["com.spotify.client.PlaybackStateChanged"] = "Spotify" })
    {
    }

    /// <summary>With names of their own, tests can announce something that no other program hears.</summary>
    internal MacNews(Dictionary<string, string> names)
    {
        (_names, _heard) = (names, Hear);
        _center = CFNotificationCenterGetDistributedCenter();
        Observer = Marshal.GetFunctionPointerForDelegate(_heard);
        foreach (var name in _names.Keys)
        {
            using var its = new MacPrograms.CoreText(name);
            CFNotificationCenterAddObserver(_center, Observer, Observer, its.Its, 0, AtOnce);
        }
    }

    public void Dispose() => CFNotificationCenterRemoveEveryObserver(_center, Observer);

    private void Hear(nint center, nint observer, nint name, nint sender, nint about)
    {
        // Nothing may go wrong here, since the system called.
        try
        {
            if (about != 0 && Name(name) is { } program && Read(program, Xml(about)) is { } its)
            {
                _last[program] = (its, DateTimeOffset.UtcNow);
            }
        }
#pragma warning disable CA1031 // Whatever it was, the next one may be right.
        catch (Exception)
#pragma warning restore CA1031
        {
            _last.Clear();
        }
    }

    private string? Name(nint name)
    {
        foreach (var (known, program) in _names)
        {
            using var its = new MacPrograms.CoreText(known);
            if (CFEqual(its.Its, name) != 0)
            {
                return program;
            }
        }

        return null;
    }

    /// <summary>What a program announced last, as far as it is by now. Null when it has said nothing.</summary>
    public Playing? Last(string program) => _last.TryGetValue(program, out var last) ? Now(last.Its, DateTimeOffset.UtcNow - last.At) : null;

    /// <summary>Where it is after some time, when the player told where it was.</summary>
    internal static Playing Now(Playing its, TimeSpan since) => !its.IsPlaying || its.Position == TimeSpan.Zero ? its
        : its with { Position = its.Position + since is var at && its.Length > TimeSpan.Zero && at > its.Length ? its.Length : at };

    /// <summary>Reads an announcement, which is a list of names and values.</summary>
    internal static Playing? Read(string program, string xml)
    {
        XElement? all;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), new() { DtdProcessing = DtdProcessing.Ignore });
            all = XDocument.Load(reader).Root?.Element("dict");
        }
        catch (XmlException)
        {
            return null;
        }

        var its = (all?.Elements("key") ?? []).Where(k => k.ElementsAfterSelf().Any()).GroupBy(k => k.Value).ToDictionary(k => k.Key, k => k.First().ElementsAfterSelf().First().Value.Trim());
        string Text(string name) => its.GetValueOrDefault(name, "");
        double Number(string name) => double.TryParse(Text(name), CultureInfo.InvariantCulture, out var number) ? number : 0;
        var length = TimeSpan.FromMilliseconds(Math.Max(Number("Total Time"), Number("Duration")));
        return Text("Player State") is not { Length: > 0 } state ? null : new(state == "Stopped" ? "" : Text("Name"), MacPlayers.NameOf(program))
        {
            Artist = Text("Artist"),
            Album = Text("Album"),
            AlbumArtist = Text("Album Artist"),
            Composer = Text("Composer"),
            Genre = Text("Genre"),
            Year = (int)Number("Year"),
            Number = (int)Number("Track Number"),
            Count = (int)Number("Track Count"),
            Disc = (int)Number("Disc Number"),
            Address = MacPlayers.SpotifyAddress(Text("Track ID")),
            Type = "music",
            Length = length,
            Position = TimeSpan.FromSeconds(Number("Playback Position")),
            IsPlaying = state == "Playing",
        };
    }

    /// <summary>The system writes it down in full, which is easier to read than its own kinds of values.</summary>
    private static string Xml(nint about)
    {
        var data = CFPropertyListCreateData(0, about, AsXml, 0, 0);
        if (data == 0)
        {
            return "";
        }

        var text = Marshal.PtrToStringUTF8(CFDataGetBytePtr(data), (int)CFDataGetLength(data));
        CFRelease(data);
        return text;
    }

    [LibraryImport(Foundation)]
    private static partial nint CFNotificationCenterGetDistributedCenter();

    [LibraryImport(Foundation)]
    private static partial void CFNotificationCenterAddObserver(nint center, nint observer, nint heard, nint name, nint sender, nint when);

    [LibraryImport(Foundation)]
    private static partial void CFNotificationCenterRemoveEveryObserver(nint center, nint observer);

    [LibraryImport(Foundation)]
    private static partial byte CFEqual(nint one, nint other);

    [LibraryImport(Foundation)]
    private static partial nint CFPropertyListCreateData(nint allocator, nint its, nint format, nuint options, nint error);

    [LibraryImport(Foundation)]
    private static partial nint CFDataGetBytePtr(nint data);

    [LibraryImport(Foundation)]
    private static partial nint CFDataGetLength(nint data);

    [LibraryImport(Foundation)]
    private static partial void CFRelease(nint its);
}
