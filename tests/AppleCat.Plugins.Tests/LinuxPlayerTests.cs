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

extern alias media;

using System.Diagnostics;
using NowPlaying;
using Tmds.DBus.Protocol;

namespace AppleCat.Plugins.Tests;

/// <summary>Asks pretend players on a bus that only this test has.</summary>
public sealed class LinuxPlayerTests
{
    private sealed class Player(string name, Dictionary<string, VariantValue> its) : IPathMethodHandler
    {
        public string Path => "/org/mpris/MediaPlayer2";

        public bool HandlesChildPaths => false;

        /// <summary>What it was told to do.</summary>
        public List<string> Told { get; } = [];

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            var member = context.Request.MemberAsString!;
            var reader = context.Request.GetBodyReader();
            if (member != "GetAll")
            {
                Told.Add(member switch
                {
                    "Set" => $"{reader.ReadString()} {reader.ReadString()} {reader.ReadVariantValue()}",
                    "SetPosition" => $"{member} {reader.ReadObjectPathAsString()} {reader.ReadInt64()}",
                    "Seek" => $"{member} {reader.ReadInt64()}",
                    _ => member,
                });
                using var nothing = context.CreateReplyWriter(null);
                context.Reply(nothing.CreateMessage());
                return ValueTask.CompletedTask;
            }

            var of = reader.ReadString();
            using var writer = context.CreateReplyWriter("a{sv}");
            writer.WriteDictionary(of == "org.mpris.MediaPlayer2" ? new Dictionary<string, VariantValue> { ["Identity"] = name } : its);
            context.Reply(writer.CreateMessage());
            return ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task Players_tell_what_they_play()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux() && (File.Exists("/usr/bin/dbus-daemon") || File.Exists("/bin/dbus-daemon")), "There is no D-Bus here.");
        using var daemon = Process.Start(new ProcessStartInfo("dbus-daemon", ["--session", "--nofork", "--nopidfile", "--print-address"]) { RedirectStandardOutput = true })!;
        try
        {
            var address = await daemon.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken);
            Assert.Empty(await Players.AskAsync(address));

            var opened = new List<DBusConnection>();
            async Task<Player> Open(string bus, string name, Dictionary<string, VariantValue> its)
            {
                var player = new Player(name, its);
                var connection = new DBusConnection(address!);
                opened.Add(connection);
                await connection.ConnectAsync();
                connection.AddMethodHandler(player);
                await connection.RequestNameAsync("org.mpris.MediaPlayer2." + bus, RequestNameOptions.None);
                return player;
            }

            var rhythmbox = await Open("a", "Rhythmbox", new()
            {
                ["CanGoNext"] = true,
                ["CanSeek"] = true,
                ["CanPlay"] = true,
                ["PlaybackStatus"] = "Paused",
                ["LoopStatus"] = "Playlist",
                ["Shuffle"] = true,
                ["Rate"] = 1.5,
                ["Volume"] = 0.4,
                ["Position"] = 65_000_000L,
                ["Metadata"] = new Dict<string, VariantValue>
                {
                    ["mpris:trackid"] = new ObjectPath("/track/3"),
                    ["xesam:title"] = "Song",
                    ["xesam:artist"] = new Array<string>(["Ann", "Bob"]),
                    ["xesam:album"] = "Album",
                    ["xesam:composer"] = new Array<string>(["Eve"]),
                    ["xesam:trackNumber"] = 3,
                    ["xesam:discNumber"] = 2,
                    ["xesam:contentCreated"] = "1999-05-01T00:00:00",
                    ["xesam:url"] = "https://example.org/song",
                    ["mpris:length"] = 225_000_000UL,
                },
            });
            await Open("vlc.instance12", "", new() { ["PlaybackStatus"] = "Playing", ["Metadata"] = new Dict<string, VariantValue> { ["xesam:url"] = "file:///home/ann/A%20Film.mkv" } });
            await Open("c", "Nothing", new() { ["PlaybackStatus"] = "Stopped" });
            await Open("playerctld", "Again", new() { ["PlaybackStatus"] = "Playing" });

            var all = await Players.AskAsync(address);
            Assert.Equal(
                new Playing("Song", "Rhythmbox")
                {
                    Artist = "Ann, Bob",
                    Album = "Album",
                    Composer = "Eve",
                    Number = 3,
                    Disc = 2,
                    Year = 1999,
                    Address = "https://example.org/song",
                    Speed = 1.5,
                    Length = TimeSpan.FromSeconds(225),
                    Position = TimeSpan.FromSeconds(65),
                    IsPlaying = false,
                    Volume = 40,
                    IsShuffled = true,
                    Repeat = "repeat all",
                },
                all[0]);

            // Where the file is stays out of it.
            Assert.Equal(new Playing("A Film", "vlc") { Type = "video", IsFileName = true, File = "/home/ann/A Film.mkv" }, all[1]);
            Assert.Equal(2, all.Count);

            // The same players, told what to do.
            var media = new media::MediaControl.MediaCommands(() => media::MediaControl.Players.FindAsync(address), TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(20));
            foreach (var (text, isDone) in new[]
                {
                    ("next", true), ("prev", false), ("play", true), ("stop", true), ("seek 2:00", true), ("volume 70", true), ("shuffle", true), ("repeat track", true),
                    ("speed 2", false), ("mute", true),
                })
            {
                Assert.Equal((text, isDone), (text, (await media.RunAsync(text + " -player Rhythmbox", new())).IsDone));
            }

            const string Its = "org.mpris.MediaPlayer2.Player ";
            Assert.Equal(["Next", "Play", "Stop", "SetPosition /track/3 120000000"], rhythmbox.Told[..4]);
            Assert.All(rhythmbox.Told[4..], told => Assert.StartsWith(Its, told, StringComparison.Ordinal));
            Assert.Equal(["Volume", "Shuffle", "LoopStatus", "Volume"], rhythmbox.Told[4..].Select(told => told.Split(' ')[1]));
            Assert.Equal(3, (await media.RunAsync("list", new())).Lines.Count);
            opened.ForEach(c => c.Dispose());
        }
        finally
        {
            daemon.Kill();
        }
    }
}
