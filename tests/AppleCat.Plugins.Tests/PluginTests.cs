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

using System.Reflection;
using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Core.Tests;
using NowPlaying;
using SystemInfo;

namespace AppleCat.Plugins.Tests;

public sealed class PluginTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-test-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>Packs a plugin as it is given out, installs it and loads it.</summary>
    private Extension Install(TestApp t, Type plugin)
    {
        var name = plugin.Assembly.GetName().Name!;
        var source = typeof(PluginTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(m => m.Key == "Plugins").Value!;
        var from = Path.Combine(_folder, "from", name);
        Directory.CreateDirectory(from);
        File.Copy(plugin.Assembly.Location, Path.Combine(from, name + ".dll"));
        File.Copy(Path.Combine(source, name, ExtensionInfo.FileName), Path.Combine(from, ExtensionInfo.FileName));
        var file = Path.Combine(_folder, name + ExtensionPackage.Ending);
        ExtensionPackage.OfPlugin(from).Save(file);
        var package = ExtensionPackage.Open(file);
        Assert.Null(t.App.Extensions.Install(package, loads: true));
        Assert.True(package.Info is { Version.Length: > 0, About.Length: > 0, Author.Length: > 0, License: "GPL-3.0-or-later" });

        // People read what is new before they update.
        Assert.Equal(package.Info.Version, package.Info.Changes[0].Version);
        return t.App.Extensions.Find(name)!;
    }

    private static Task<bool> Type(TestApp t, string text) => Commands.TypedAsync(t.App, t.Network.Server, text);

    [Fact]
    public void System_info_fills_in_the_format() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        var it = Install(t, typeof(SystemInfoPlugin));
        Assert.True(await Type(t, "/sysinfo -me"));
        var said = t.Listener.Said[^1];
        Assert.Contains("Windows", said, StringComparison.Ordinal);
        Assert.Contains($"{Environment.ProcessorCount} threads", said, StringComparison.Ordinal);
        Assert.DoesNotContain("$", said, StringComparison.Ordinal);
        Assert.DoesNotContain(", ,", said, StringComparison.Ordinal);

        Assert.True(await Type(t, "/set SystemInfo.format /me has $memory[ and $nothing][, $cores]"));
        Assert.True(await Type(t, "/set SystemInfo.sizes GiB"));
        Assert.True(await Type(t, "/set SystemInfo.decimals 1"));
        Assert.True(await Type(t, "/sysinfo -me"));
        Assert.Matches($@"me has \d+\.\d GiB\[ and \$nothing\], {Environment.ProcessorCount}$", t.Listener.Said[^1]);
        Assert.False(await Type(t, "/set SystemInfo.decimals 3"));
        Assert.NotNull(it.WhyNot(it.OwnSettings[0], " "));
        Assert.All(it.OwnSettings, s => Assert.Null(it.WhyNot(s, s.Usual)));

        // One part by its name, all of them only for the user, and none that isn't there.
        Assert.True(await Type(t, "/sysinfo cores memoryload -me"));
        Assert.Matches($@"Threads: {Environment.ProcessorCount}, Memory in use: \d+%$", t.Listener.Said[^1]);
        Assert.True(await Type(t, "/sysinfo list"));
        Assert.EndsWith("parts listed", t.Listener.Said[^1], StringComparison.Ordinal);
        var listed = t.Network.Server.Lines.Where(l => l.Text.StartsWith("computername, ", StringComparison.Ordinal)).ToList();
        Assert.EndsWith("(says something about you)", Assert.Single(listed).Text, StringComparison.Ordinal);
        Assert.False(await Type(t, "/sysinfo nothing"));
        Assert.Contains("cpuload", Completion.Start(t.Network.Server, "/sysinfo cpu", 12)!.Choices);
        Assert.True(it.OwnSettings[0].HasVariables);
        Assert.DoesNotContain("$", Variables.Fill("$sysedition $sysversion $sysbuild $cpuspeed $cpuload $gpumemory $screens $scale $theme $audio $connection $traffic $started $processes", t.Network), StringComparison.Ordinal);
        foreach (var name in new[] { "memoryused", "memoryfree", "storage", "uptime", "screen" })
        {
            Assert.NotEqual("$" + name, Variables.Fill("$" + name, t.Network));
        }
    });

    [Theory]
    [InlineData(0, 0, 0, 5, "0m", "5s", "0 minutes")]
    [InlineData(0, 0, 7, 5, "7m", "7m 5s", "7 minutes")]
    [InlineData(0, 1, 0, 5, "1h 0m", "1h 0m 5s", "1 hour")]
    [InlineData(2, 3, 4, 5, "2d 3h", "2d 3h 4m 5s", "2 days and 3 hours")]
    public void Time_since_restart_is_written_as_wanted(int days, int hours, int minutes, int seconds, string brief, string full, string words)
    {
        var time = new TimeSpan(days, hours, minutes, seconds);
        Assert.Equal((brief, full, words),
            (SystemInfoPlugin.Length(time, "short"), SystemInfoPlugin.Length(time, "long"), SystemInfoPlugin.Length(time, "words")));
    }

    [Fact]
    public void Sizes_are_written_as_wanted()
    {
        const long Bytes = 32L << 30;
        Assert.Equal(("32 GB", "34.4 GB", "32.00 GiB", ""),
            (SystemInfoPlugin.Size(Bytes, "GB", 0), SystemInfoPlugin.Size(Bytes, "GB1000", 1), SystemInfoPlugin.Size(Bytes, "GiB", 2), SystemInfoPlugin.Size(0, "GB", 0)));

        // Large ones in TB, always with a decimal place, and small ones in MB.
        const long Drive = 2_000_398_934_016;
        Assert.Equal(("1.8 TB", "2.0 TB", "1.82 TiB", "1863 GB", "512 MB", "0.5 GB", "0.03 TB"),
            (SystemInfoPlugin.Size(Drive, "GB", 0), SystemInfoPlugin.Size(Drive, "GB1000", 0), SystemInfoPlugin.Size(Drive, "GiB", 2), SystemInfoPlugin.Size(Drive, "GB", 0, "G"),
                SystemInfoPlugin.Size(512L << 20, "GB", 0), SystemInfoPlugin.Size(512L << 20, "GB", 1, "G"), SystemInfoPlugin.Size(Bytes, "GB", 2, "T")));
    }

    [Fact]
    public void Everything_is_in_the_presets_for_everything() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        var it = Install(t, typeof(SystemInfoPlugin));
        Assert.True(await Type(t, "/sysinfo list"));
        var personal = t.Network.Server.Lines.Where(l => l.Text.EndsWith("(says something about you)", StringComparison.Ordinal)).Select(l => l.Text.Split(',')[0]).ToHashSet();
        Assert.NotEmpty(personal);
        HashSet<string> Used(int preset) => [.. System.Text.RegularExpressions.Regex.Matches(it.OwnSettings[0].Presets.Where(p => p.Name.StartsWith("Everything", StringComparison.Ordinal)).ElementAt(preset).Value, @"\$(\w+)").Select(m => m.Groups[1].Value)];

        // The main screen is among all of them.
        var all = it.Variables.Select(v => v.Name).Where(n => n != "screen").ToHashSet();
        Assert.True(all.SetEquals(Used(1)), string.Join(' ', all.Except(Used(1))));
        Assert.True(all.Except(personal).ToHashSet().SetEquals(Used(0)));
    });

    [Fact]
    public void Presets_only_use_variables_that_there_are() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        foreach (var plugin in new[] { typeof(NowPlayingPlugin), typeof(SystemInfoPlugin) })
        {
            var it = Install(t, plugin);
            var known = it.Variables.Select(v => v.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Assert.True(known.Count > 10);
            foreach (var setting in it.OwnSettings.Where(s => s.HasVariables))
            {
                Assert.Equal(setting.Usual, setting.Presets[0].Value);
                foreach (var (_, value) in setting.Presets)
                {
                    Assert.All(System.Text.RegularExpressions.Regex.Matches(value, @"\$(\w+)").Select(m => m.Groups[1].Value), v => Assert.Contains(v, known));
                }
            }
        }
    });

    [Fact]
    public void Now_playing_loads_and_always_answers() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        var it = Install(t, typeof(NowPlayingPlugin));
        Assert.Equal("Now playing", it.Title);

        // Whatever this computer happens to play, or nothing.
        await Type(t, "/np -me");
        Assert.NotEmpty(t.Listener.Said[^1]);
        Assert.DoesNotContain("$", t.Listener.Said[^1], StringComparison.Ordinal);
        Assert.NotEqual("$albumartist $playstate", Variables.Fill("$albumartist $playstate", t.Network));
    });

    [Fact]
    public void New_tracks_are_announced_where_the_user_wants_it() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        var it = Install(t, typeof(NowPlayingPlugin));
        Assert.False(await Type(t, "/np auto on"));
        var ann = t.Network.OpenChat("ann");
        Assert.True(await Commands.TypedAsync(t.App, ann, "/np auto"));
        Assert.Equal("Net/ann", it.Read(it.OwnSettings.First(s => s.Name == "announce_in")));
        Assert.True(await Commands.TypedAsync(t.App, ann, "/np auto off"));
        Assert.Equal("", it.Read(it.OwnSettings.First(s => s.Name == "announce_in")));
        Assert.False(await Type(t, "/np dance"));
        Assert.Contains("dance", t.Listener.Said[^1], StringComparison.OrdinalIgnoreCase);
    });

    [Fact]
    public void A_track_is_announced_once_it_has_played_for_a_while()
    {
        var watch = new TrackWatch();
        var now = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
        IReadOnlyList<string> See(string? track, int seconds)
        {
            now = now.AddSeconds(seconds);
            return watch.See(track, now, ["Net/#a"], TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(3));
        }

        // What played already is no news, and one that is skipped isn't told.
        Assert.Empty(See("One", 0));
        Assert.Empty(See("One", 60));
        Assert.Empty(See("Two", 5));
        Assert.Empty(See("Three", 5));
        Assert.Empty(See("Three", 20));

        // Pausing doesn't count as playing.
        Assert.Empty(See(null, 5));
        Assert.Empty(See(null, 300));
        Assert.Empty(See("Three", 5));
        Assert.Equal(["Net/#a"], See("Three", 5));
        Assert.Empty(See("Three", 200));

        // The next only after three minutes in the same place, and never the same twice.
        Assert.Empty(See("Four", 0).Concat(See("Three", 5)));
        Assert.Equal(["Net/#a"], See("Five", 0).Concat(See("Five", 30)));
        Assert.Empty(See("Six", 5).Concat(See("Six", 60)));
        Assert.Equal(["Net/#a"], See("Six", 120));
    }

    [Fact]
    public void What_plays_is_chosen_among_the_players()
    {
        NowPlayingPlugin.Playing[] all = [new("Paused", "Spotify") { IsPlaying = false }, new("", "Steam"), new("Video", "Brave"), new("Song", "Foobar2000") { Artist = "Ann" }];
        Assert.Equal("Video", NowPlayingPlugin.Choose(all, "", takesPaused: false)?.Track);
        Assert.Equal("Ann - Song", NowPlayingPlugin.Choose(all, "edge, brave", takesPaused: true)?.Track);
        Assert.Null(NowPlayingPlugin.Choose(all, "Brave,Foobar2000", takesPaused: false));
        Assert.Equal("Paused", NowPlayingPlugin.Choose(all, "Brave,Foobar2000", takesPaused: true)?.Track);
    }

    [Theory]
    [InlineData("Spotify.exe", "Spotify")]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify")]
    [InlineData("Brave", "Brave")]
    [InlineData("Brave.ABCDEF", "Brave")]
    [InlineData("MSEdge", "Edge")]
    [InlineData("308046B0AF4A39CB", "Firefox")]
    [InlineData(@"{6D809377}\foobar2000\foobar2000.exe", "Foobar2000")]
    [InlineData("", "")]
    public void Players_have_readable_names(string id, string name) => Assert.Equal(name, NowPlayingPlugin.PlayerName(id));

    [Theory]
    [InlineData(0, "")]
    [InlineData(65, "1:05")]
    [InlineData(3725, "1:02:05")]
    public void Lengths_are_written_as_players_do(int seconds, string text) => Assert.Equal(text, NowPlayingPlugin.Length(TimeSpan.FromSeconds(seconds)));
}
