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

using AppleCat.Core;
using AppleCat.Core.Tests;
using Microsoft.Extensions.Time.Testing;
using NowPlaying;

namespace AppleCat.Plugins.Tests;

// The players have a real deadline, even while other tests are keeping the worker threads busy.
[CollectionDefinition(DisableParallelization = true)]
public sealed class PlayersAlone;

/// <summary>With pretend players only. What is really open on this computer is neither asked nor told.</summary>
[Collection<PlayersAlone>]
public sealed class NowPlayingTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-test-").FullName;
    private readonly List<Playing> _open = [new("Song", "Spotify") { Artist = "Ann" }];

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void A_song_can_finish_after_the_clocks_change()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        var start = new DateTimeOffset(2026, 3, 8, 6, 58, 0, TimeSpan.Zero);
        Assert.Equal(new DateTime(2026, 3, 8, 3, 2, 0), NowPlayingPlugin.Ends(start, TimeSpan.FromMinutes(4), zone));
    }

    private NowPlayingPlugin Plugin(Func<Playing, string>? address = null) => new()
    {
        AskPlayers = () => Task.FromResult<IReadOnlyList<Playing>>([.. _open]),
        AskAddress = address ?? (static _ => "https://example.org/song"),
        AskSite = static _ => "YouTube",
    };

    private static async Task JoinAsync(TestApp t, ScriptedServer server, params string[] channels)
    {
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN");
        await server.Send([.. channels.SelectMany(c => new[] { $":me!u@h JOIN {c}", $":s 353 me = {c} :me ann", $":s 366 me {c} :End" })]);
        await connecting;
        await t.Until(() => channels.All(c => t.Network.Find(c) is { IsIn: true }), "the channels");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_menu_asks_the_player_even_with_another_command(bool script) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config("#a"), folder: Path.Combine(_folder, "data")) { Server = server };
        await PluginTests.OtherCommand(t, script, "np");
        Apart.Start(t, Plugin());
        await JoinAsync(t, server, "#a");
        var a = t.Conversation("#a");
        t.App.Current = a;
        var since = server.Received.Count;
        var before = t.Listener.Said.Count;
        PluginTests.Choose(t, a, "hear_playing");
        await t.Until(() => t.Listener.Said.Count > before || a.Lines.Any(l => l.Text.Contains("Other command", StringComparison.Ordinal)), "the private answer");
        Assert.EndsWith("me is listening to Ann - Song on YouTube", t.App.Announcer.Last, StringComparison.Ordinal);
        Assert.DoesNotContain(await server.Rest(t, since), l => l.StartsWith("PRIVMSG ", StringComparison.Ordinal));
        PluginTests.Choose(t, a, "tell_playing");
        Assert.Contains("listening to Ann - Song", await server.Expect("PRIVMSG #a"), StringComparison.Ordinal);
    });

    [Fact]
    public void A_late_player_can_answer_the_next_time_the_status_is_asked_for() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        var first = new TaskCompletionSource<IReadOnlyList<Playing>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var plugin = new NowPlayingPlugin
        {
            AskPlayers = () =>
            {
                entered.TrySetResult();
                return first.Task;
            },
        };
        var it = Apart.Start(t, plugin);
        var reading = plugin.StatusAsync(it, () => "Song");
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Assert.Null(await reading.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        }
        finally
        {
            first.TrySetResult([.. _open]);
        }

        Assert.Equal("Song", await plugin.StatusAsync(it, () => "Song"));
    });

    [Theory]
    [InlineData("site", "YouTube")]
    [InlineData("playedon", "YouTube")]
    [InlineData("link", "https://example.org/song")]
    [InlineData("others", "VLC")]
    [InlineData("players", "Brave, VLC")]
    public void The_status_bar_does_not_wait_for_a_browser_or_ask_players_twice(string variable, string expected) => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        var ui = SynchronizationContext.Current!;
        var calls = 0;

        // The answer depends on the window being able to do something else meanwhile.
        string Answer(string text)
        {
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            ui.Post(_ => ready.SetResult(), null);
            return ready.Task.Wait(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken) ? text : "late";
        }

        Apart.Start(t, new NowPlayingPlugin
        {
            AskPlayers = () =>
            {
                Interlocked.Increment(ref calls);
                return Task.FromResult<IReadOnlyList<Playing>>([new("Song", "Brave"), new("Album", "VLC")]);
            },
            AskAddress = _ => Answer("https://example.org/song"),
            AskSite = _ => Answer("YouTube"),
        });
        var server = t.Network.Server;
        Assert.True(await Commands.TypedAsync(t.App, server, "/set standin.statusbar_format Value $" + variable));
        Assert.True(await Commands.TypedAsync(t.App, server, "/set standin.statusbar on"));
        await t.Until(() => t.App.Extensions.StatusTexts.Count > 0, "the status bar");
        Assert.Equal("Value " + expected, Assert.Single(t.App.Extensions.StatusTexts));
        Assert.Equal(1, calls);
    });

    [Theory]
    [InlineData("Firefox is playing media")]
    [InlineData("Wiedergabe von Medien in Firefox")]
    public void A_browser_notice_is_not_a_track(string title) => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        _open[0] = new(title, "Firefox");
        Apart.Start(t, Plugin());
        Assert.False(await Commands.TypedAsync(t.App, t.Network.Server, "/np -me"));
        Assert.Equal("Firefox doesn't tell what is playing", t.App.Announcer.Last);
        Assert.Empty(Variables.Fill("$np.track", t.Network));
        Assert.Null(NowPlayingPlugin.Choose(_open, "", takesPaused: false));
        _open[0] = _open[0] with { Artist = "Ann" };
        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/np -me"));
        Assert.Contains("Ann - " + title, t.App.Announcer.Last, StringComparison.Ordinal);
    });

    [Fact]
    public void It_answers_whatever_plays() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        var it = Apart.Start(t, Plugin());
        Assert.Equal("Now playing", it.Title);
        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/np -me"));
        Assert.EndsWith("me is listening to Ann - Song on YouTube", t.App.Announcer.Last, StringComparison.Ordinal);
        Assert.Equal("Ann - Song https://example.org/song", Variables.Fill("$np.track $np.link", t.Network));
        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/np list"));
        _open.Clear();
        Assert.False(await Commands.TypedAsync(t.App, t.Network.Server, "/np"));
        Assert.Equal("Nothing is playing", t.App.Announcer.Last);
    });

    [Fact]
    public void Ignored_players_are_only_named_in_the_private_list() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        _open.Add(new("Movie", "Edge"));
        _open.Add(new("Other", "VLC"));
        Apart.Start(t, Plugin());
        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/set standin.ignored_players edge"));
        Assert.Equal("Spotify, VLC | VLC", Variables.Fill("$np.players | $np.others", t.Network));
        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/np list"));
        Assert.Contains(t.Network.Server.Lines, l => l.Text.Contains("Edge", StringComparison.Ordinal) && l.Text.Contains("ignored", StringComparison.Ordinal));
    });

    [Theory]
    [InlineData("Ann - Song - VLC media player", "listening to Ann - Song")]
    [InlineData("Ann - Song.mp3 - VLC media player", "listening to Ann - Song")]
    [InlineData("A Film.mkv - VLC media player", "watching A Film")]
    public void A_player_of_both_is_told_by_the_file(string title, string words) => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        Apart.Start(t, new NowPlayingPlugin { AskPlayers = () => Task.FromResult<IReadOnlyList<Playing>>([WindowTitles.Read("vlc", title)!]), AskAddress = static _ => "", AskSite = static _ => "" });
        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/np -me"));
        Assert.Contains("me is " + words, t.App.Announcer.Last, StringComparison.Ordinal);
    });

    /// <summary>Browsers call everything music, so the site tells whether something is watched.</summary>
    [Fact]
    public void Films_are_watched_and_songs_are_heard() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        var site = "";
        Apart.Start(t, new NowPlayingPlugin { AskPlayers = () => Task.FromResult<IReadOnlyList<Playing>>([.. _open]), AskAddress = static _ => "", AskSite = _ => site });
        async Task Says(string on, Playing playing, string words)
        {
            (site, _open[0]) = (on, playing with { Type = "music" });
            Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/np -me"));
            Assert.EndsWith("me is " + words, t.App.Announcer.Last, StringComparison.Ordinal);
        }

        await Says("Disney+", new("A Film", "Edge"), "watching A Film on Disney+");
        await Says("", new("A Film", "Prime Video"), "watching A Film on Prime Video");
        await Says("", new("A Show | Hulu", "Chrome") { Artist = "hulu.com", AlbumArtist = "hulu.com" }, "watching A Show on Hulu");
        await Says("Netflix", new("Netflix", "Brave"), "watching Netflix on Brave");
        await Says("Spotify", new("Song", "Brave") { Artist = "Ann" }, "listening to Ann - Song on Spotify");
        await Says("YouTube", new("Cats", "Brave") { Artist = "Ann" }, "listening to Ann - Cats on YouTube");
        await Says("YouTube", new("Song", "Brave") { Artist = "Ann - Topic" }, "listening to Ann - Song on YouTube");
        await Says("YouTube", new("Ann - Song (Official Video)", "Brave") { Artist = "Ann" }, "listening to Ann - Song (Official Video) on YouTube");
        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/set standin.watched_sites youtube, Twitch"));
        await Says("YouTube", new("Cats", "Brave") { Artist = "Ann" }, "watching Ann - Cats on YouTube");

        // With nothing of its own for videos, all is told the same way.
        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/set -clear standin.video_format"));
        await Says("Hulu", new("A Show", "Brave"), "listening to A Show on Hulu");
    });

    [Theory]
    [InlineData("https://www.disneyplus.com/play/1", "Disney+", true)]
    [InlineData("https://play.hbomax.com/video/1", "HBO Max", true)]
    [InlineData("https://www.amazon.co.uk/gp/video/detail/1", "Prime Video", true)]
    [InlineData("https://www.amazon.com/dp/1", "", false)]
    [InlineData("https://www.bbc.co.uk/iplayer/episode/1", "BBC iPlayer", true)]
    [InlineData("https://www.bbc.co.uk/sounds/play/1", "BBC Sounds", false)]
    [InlineData("https://gem.cbc.ca/show", "CBC Gem", true)]
    [InlineData("https://music.youtube.com/watch?v=1", "YouTube Music", false)]
    [InlineData("https://notnetflix.com/", "", false)]
    public void Sites_are_known_by_their_address(string address, string site, bool isWatched) =>
        Assert.Equal((site, isWatched), (WebSites.OfAddress(address), WebSites.IsWatched(WebSites.OfAddress(address))));

    [Fact]
    public void Announcing_new_tracks_can_be_changed_for_one_chat() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        var it = Apart.Start(t, Plugin());
        Task<bool> Type(string text) => Commands.TypedAsync(t.App, t.Network.Server, text);
        Assert.False(await Type("/np auto on"));
        var ann = t.Network.OpenChat("ann");
        Assert.True(await Commands.TypedAsync(t.App, ann, "/np auto"));
        var here = Assert.Single(it.SettingsOf(ann));
        Assert.Equal("on", it.Read(here, ann));
        Assert.Equal("off", it.Read(here, t.Network.OpenChat("bob")));
        Assert.True(await Commands.TypedAsync(t.App, ann, "/np auto list"));
        Assert.EndsWith("in 1 place", t.Listener.Said[^1], StringComparison.Ordinal);
        Assert.True(await Commands.TypedAsync(t.App, ann, "/np auto off"));
        Assert.Equal("off", it.Read(here, ann));
        Assert.False(await Commands.TypedAsync(t.App, ann, "/np all"));
        Assert.False(await Commands.TypedAsync(t.App, ann, "/np auto of"));
        Assert.Equal("off", it.Read(here, ann));
        Assert.False(await Type("/np dance"));
        Assert.Contains("dance", t.Listener.Said[^1], StringComparison.OrdinalIgnoreCase);
    });

    /// <summary>By the time that a track is announced, another tab can be in front.</summary>
    [Fact]
    public void The_link_is_looked_up_as_a_track_starts() => OneThread.Run(async () =>
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"), clock: clock);
        var asked = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Apart.Start(t, Plugin(p =>
        {
            asked.Enqueue(p.Track);
            return "https://example.org/song";
        }));
        var ann = t.Network.OpenChat("ann");
        Assert.True(await Commands.TypedAsync(t.App, ann, "/np auto on"));
        async Task PassAsync()
        {
            for (var i = 0; i < 4; i++)
            {
                clock.Advance(TimeSpan.FromSeconds(5));
                t.App.Tick();
                await Task.Delay(30, TestContext.Current.CancellationToken);
            }
        }

        // The usual words have no link.
        await PassAsync();
        Assert.Empty(asked);
        Assert.True(await Commands.TypedAsync(t.App, ann, "/set standin.format /me is listening to $track[ $link]"));
        _open[0] = new("Other", "Spotify") { Artist = "Ann" };
        await PassAsync();
        await t.Until(() => !asked.IsEmpty, "the question");
        Assert.Equal(["Ann - Other"], asked);
    });

    [Fact]
    public void Only_what_went_out_counts_as_told() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config("#a", "#b"), folder: Path.Combine(_folder, "data")) { Server = server };
        var it = Apart.Start(t, Plugin());
        await JoinAsync(t, server, "#a", "#b");
        var (a, b) = (t.Conversation("#a"), t.Conversation("#b"));
        Task<bool> Type(string text) => Commands.TypedAsync(t.App, a, text);
        Assert.True(await Type("/np auto on"));
        Assert.True(await Commands.TypedAsync(t.App, b, "/np auto on"));

        // Something else refuses what goes to one of them.
        var refused = new HashSet<Conversation> { b };
        it.OnSending((where, text) => refused.Contains(where) ? "" : text);
        foreach (var text in new[] { "/np all -me", "/np all,-me", "/np -ME", "/np ,-me" })
        {
            Assert.True(await Type(text), text);
        }

        Assert.DoesNotContain(await server.Rest(t), l => l.Contains("PRIVMSG", StringComparison.Ordinal));
        Assert.True(await Type("/np all"));
        Assert.EndsWith("Told in 1 place. It couldn't be told in Net/#b", t.App.Announcer.Last, StringComparison.Ordinal);
        refused.Add(a);
        Assert.False(await Type("/np all"));
        Assert.EndsWith("It couldn't be told in Net/#a, Net/#b", t.App.Announcer.Last, StringComparison.Ordinal);
        await server.Expect("PRIVMSG #a");
        Assert.Single(await server.Rest(t), l => l.Contains("PRIVMSG", StringComparison.Ordinal));
    });

    /// <summary>The name of a file can say something that was never meant for others.</summary>
    [Fact]
    public void The_name_of_a_file_is_told_when_the_user_asks_and_not_by_itself() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config("#a"), folder: Path.Combine(_folder, "data")) { Server = server };
        Apart.Start(t, Plugin());
        await JoinAsync(t, server, "#a");
        var a = t.Conversation("#a");
        Task<bool> Type(string text) => Commands.TypedAsync(t.App, a, text);
        _open[0] = WindowTitles.Read("vlc", "my_holiday_with_eve.mkv - VLC media player")!;
        Assert.True(_open[0].IsFileName);
        Assert.True(await Type("/np"));
        Assert.Contains("watching my holiday with eve", await server.Expect("PRIVMSG"), StringComparison.Ordinal);
        Assert.True(await Type("/np auto on"));
        Assert.True(await Type("/np all"));
        Assert.Contains("watching my holiday with eve", await server.Expect("PRIVMSG"), StringComparison.Ordinal);
        Assert.Equal("[]", Variables.Fill("[$np.track$np.title]", t.Network));
        var before = server.Received.Count(l => l.Contains("PRIVMSG", StringComparison.Ordinal));
        Assert.True(await Type("/np -me"));
        Assert.EndsWith("my holiday with eve on YouTube", t.App.Announcer.Last, StringComparison.Ordinal);
        Assert.Equal(before, (await server.Rest(t)).Count(l => l.Contains("PRIVMSG", StringComparison.Ordinal)));

        // Another that plays too is told by itself instead.
        _open.Add(new("Song", "Spotify"));
        await Type("/np list");
        Assert.Equal("[Song]", Variables.Fill("[$np.title]", t.Network));
        _open.RemoveAt(1);
        Assert.True(await Type("/set standin.file_names on"));
        await Type("/np list");
        Assert.Equal("[my holiday with eve]", Variables.Fill("[$np.title]", t.Network));
    });

    [Theory]
    [InlineData("vlc", "Ann - Song - VLC media player", false)]
    [InlineData("vlc", "ann - song.mp3 - VLC media player", true)]
    [InlineData("mpv", "clip.webm - mpv", true)]
    [InlineData("foobar2000", "Ann - [Album #03] Song  [foobar2000]", false)]
    public void Names_of_files_are_known(string program, string title, bool isFile) => Assert.Equal(isFile, WindowTitles.Read(program, title)!.IsFileName);

    [Fact]
    public async Task Two_open_files_are_each_read_once()
    {
        var count = 0;
        Playing? Read(string file)
        {
            Interlocked.Increment(ref count);
            return new("Music", "") { Album = Path.GetFileName(file) };
        }

        foreach (var name in new[] { "a", "b", "a", "b" })
        {
            var completed = await AudioFiles.CompleteAsync(new("Song", "VLC") { File = Path.Combine(_folder, name) }, Read);
            Assert.Equal(name, completed.Album);
        }

        Assert.Equal(2, count);
    }

    [Fact]
    public async Task A_file_with_a_title_isnt_known_by_its_name()
    {
        Assert.Equal((true, false, false), (FileNames.IsOne("clip.webm"), FileNames.IsOne("Learn main.ts"), FileNames.IsOne("Song")));
        var file = Path.Combine(_folder, "a_quiet_song.mp3");
        File.WriteAllText(file, "not music");
        Assert.True((await AudioFiles.CompleteAsync(new("a quiet song", "Winamp") { File = file })).IsFileName);
        Assert.True((await AudioFiles.CompleteAsync(new("quiet song", "Winamp") { Artist = "a", File = Path.Combine(_folder, "a - quiet song.mp3") })).IsFileName);
        Assert.False((await AudioFiles.CompleteAsync(new("Song", "Winamp") { File = file })).IsFileName);
        var facts = new Playing("Quiet", "") { Album = "Mine" };
        Assert.Equal(("a quiet song", false), (AudioFiles.Join(new("a quiet song", "Winamp") { File = file }, facts).Title, AudioFiles.Join(new("a quiet song", "Winamp") { File = file }, facts).IsFileName));
        Assert.Equal(("Quiet", false), (AudioFiles.Join(new("a quiet song", "vlc") { File = file, IsFileName = true }, facts).Title, AudioFiles.Join(new("x", "vlc") { File = file, IsFileName = true }, facts).IsFileName));
    }

    [Fact]
    public void A_player_that_cannot_answer_says_why() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        Apart.Start(t, new NowPlayingPlugin { AskPlayers = () => throw new InvalidOperationException("No session bus") });
        Assert.False(await Commands.TypedAsync(t.App, t.Network.Server, "/np -me"));
        Assert.Equal("The players can't be asked now: No session bus", t.App.Announcer.Last);
    });

    [Fact]
    public void The_status_bar_reports_a_player_failure_once_until_it_works() => OneThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var t = new TestApp(clock: clock, folder: Path.Combine(_folder, "data"));
        var works = false;
        var plugin = new NowPlayingPlugin
        {
            AskPlayers = () => works ? Task.FromResult<IReadOnlyList<Playing>>([.. _open]) : throw new InvalidOperationException("No session bus"),
        };
        var it = Apart.Start(t, plugin);
        for (var i = 0; i < 10; i++)
        {
            clock.Advance(TimeSpan.FromMinutes(11));
            Assert.Null(await plugin.StatusAsync(it, () => "Song"));
        }

        Assert.Equal("Script standin: InvalidOperationException", Assert.Single(t.Failures).Message);
        t.Failures.Clear();
        works = true;
        Assert.Equal("Song", await plugin.StatusAsync(it, () => "Song"));
        works = false;
        Assert.Null(await plugin.StatusAsync(it, () => "Song"));
        Assert.Equal("Script standin: InvalidOperationException", Assert.Single(t.Failures).Message);
        t.Failures.Clear();
    });

    [Fact]
    public void A_track_reaches_the_channel_inside_a_shared_buffer() => OneThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config("#a", "#b"), folder: Path.Combine(_folder, "data"), clock: clock) { Server = server };
        var asked = 0;
        Apart.Start(t, new NowPlayingPlugin
        {
            AskPlayers = () => Task.FromResult<IReadOnlyList<Playing>>([new(Interlocked.Increment(ref asked) == 1 ? "Song" : "Next", "Spotify") { Artist = "Ann" }]),
            AskAddress = static _ => "https://example.org/song",
            AskSite = static _ => "YouTube",
        });
        await JoinAsync(t, server, "#a", "#b");
        var a = t.Conversation("#a");
        t.App.Current = a;
        Assert.True(await Commands.TypedAsync(t.App, a, "/np auto on"));
        Assert.True(await Commands.TypedAsync(t.App, a, "/buffer new pets #a #b"));
        Assert.True(await Commands.TypedAsync(t.App, a, "/np auto list"));
        Assert.EndsWith("in 1 place", t.Listener.Said[^1], StringComparison.Ordinal);
        var since = server.Received.Count;
        var next = server.Expect("PRIVMSG");
        await t.Until(() =>
        {
            clock.Advance(TimeSpan.FromSeconds(5));
            t.App.Tick();
            return next.IsCompleted;
        }, "the track in #a");
        Assert.Contains("listening to Ann - Next", await next, StringComparison.Ordinal);
        var line = Assert.Single(await server.Rest(t, since), l => l.StartsWith("PRIVMSG ", StringComparison.Ordinal));
        Assert.StartsWith("PRIVMSG #a ", line, StringComparison.Ordinal);
    });

    /// <summary>Two networks that have the same name are still two.</summary>
    [Fact]
    public void Each_network_has_its_own_places() => OneThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var server = new ScriptedServer();
        var other = new NetworkConfig { Name = "Net", Host = "irc.test", Nick = "me" };
        await using var t = new TestApp(clock: clock, settings: new Settings { Networks = [other, server.Config("#a")] }, folder: Path.Combine(_folder, "data")) { Server = server };
        Apart.Start(t, Plugin());
        var network = t.App.Networks[1];
        t.App.Networks[0].Open("#a", ConversationKind.Channel);
        var connecting = network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :me ann", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => network.Find("#a") is { IsIn: true }, "the channel");
        Assert.True(await Commands.TypedAsync(t.App, network.Find("#a")!, "/np auto on"));
        for (var i = 0; i < 20 && !server.Received.Any(l => l.Contains("PRIVMSG", StringComparison.Ordinal)); i++)
        {
            clock.Advance(TimeSpan.FromSeconds(5));
            t.App.Tick();
            await Task.Delay(20, TestContext.Current.CancellationToken);
            _open[0] = _open[0] with { Title = i < 3 ? "Song" : "Next" };
        }

        Assert.Contains("listening to Ann - Next", await server.Expect("PRIVMSG #a"), StringComparison.Ordinal);
    });

#if WINDOWS
    /// <summary>A song or a page can be called anything, and that goes into messages.</summary>
    [Fact]
    public void What_plays_is_told_in_plain_words()
    {
        const string Odd = "\u202EC\u0002at\u0003" + "04,05s\u2066\nand\tdogs\u0007";
        var its = WebSites.Tidy(new(Odd, Odd) { Artist = Odd, Album = Odd, AlbumArtist = Odd, Genre = Odd, Subtitle = Odd, Composer = Odd, Publisher = Odd, Comment = Odd, Format = Odd, Site = Odd });
        Assert.All([its.Title, its.Player, its.Artist, its.Album, its.AlbumArtist, its.Genre, its.Subtitle, its.Composer, its.Publisher, its.Comment, its.Format, its.Site], text => Assert.Equal("Cats and dogs", text));
        var words = WebSites.Tidy(new("Caf\u00E9 \u2013 \u732B \U0001F408", "VLC") { Artist = "Ann & Bob" });
        Assert.Equal(("Caf\u00E9 \u2013 \u732B \U0001F408", "Ann & Bob"), (words.Title, words.Artist));
    }

    [Theory]
    [InlineData("4DF9E0F8.Netflix_mcm4njqhnhss8!Netflix.App", "Netflix")]
    [InlineData("AmazonVideo.PrimeVideo_pwbj9vvecjh7j!App", "Prime Video")]
    [InlineData("Disney.37853FC22B2CE_6rarf9sa4v8jt!App", "Disney+")]
    public void Streaming_apps_have_their_own_names(string id, string name) => Assert.Equal(name, WindowsNames.Of(id));

    [Fact]
    public void A_matching_title_without_a_tab_identity_cannot_give_an_old_address()
    {
        var now = DateTimeOffset.UtcNow;
        var song = new Playing("Song", "Brave") { Length = TimeSpan.FromMinutes(3) };
        var seen = WindowsBrowsers.Decide([(1, "https://example.org/one")], null, song, [1], () => [], now);
        Assert.NotNull(seen);
        var other = new Page("Song - Cats", "", "Brave", 0, false, true, false) { Handle = 1 };
        Assert.Null(WindowsBrowsers.Decide([], seen, song, [1], () => [other], now.AddMinutes(1)));
    }

    [Fact]
    public void The_page_that_plays_is_told_only_when_it_is_sure()
    {
        var now = DateTimeOffset.UtcNow;
        var song = new Playing("Song", "Brave") { Length = TimeSpan.FromMinutes(3) };
        Page Tab(string title, bool isPrivate = false, nint window = 1) => new(title, "", "Brave", 0, false, false, isPrivate) { Handle = window, TabId = "first" };
        WindowsBrowsers.Seen? Decide((nint, string?)[] shown, WindowsBrowsers.Seen? before, Page[] tabs, int minutes = 0) =>
            WindowsBrowsers.Decide(shown, before, song, [1, 2], () => tabs, now.AddMinutes(minutes));
        var shown = Tab("Song - Cats") with { IsShown = true, Address = "https://example.org/one" };
        var seen = Decide([(1, shown.Address)], null, [shown])!;
        Assert.Equal("https://example.org/one", seen.Address);

        // It plays on behind another tab.
        Assert.Equal(seen, Decide([], seen, [Tab("Mail"), Tab("Song - Cats")], 12));
        Assert.Null(Decide([], seen, [Tab("Song - Cats") with { TabId = "second" }]));
        Assert.Null(Decide([], seen, [Tab("Song - Cats") with { TabId = "" }]));
        Assert.Null(Decide([], seen, [shown with { Address = "https://example.org/two" }]));
        Assert.Null(Decide([], seen, [Tab("Song - Cats") with { Address = "https://example.org/two" }]));

        // Another page with the same title, a private one, or nothing like it any more.
        Assert.Equal("https://example.org/two", Decide([(1, "https://example.org/two")], seen, [])!.Address);
        Assert.Null(Decide([(1, "https://example.org/one"), (2, "https://example.org/two")], seen, []));
        Assert.Null(Decide([(1, "https://example.org/one"), (2, null)], seen, []));
        Assert.Null(Decide([(1, "")], seen, []));
        Assert.Null(Decide([], seen, [Tab("Song - Cats", isPrivate: true)]));
        Assert.Null(Decide([], seen, [Tab("Song - Cats"), Tab("Song - Dogs")]));
        Assert.Null(Decide([], seen, [Tab("Mail")]));
        Assert.Null(Decide([], seen, [Tab("Song - Cats")], 14));
        Assert.Null(Decide([], seen with { Window = 3 }, [Tab("Song - Cats", window: 3)]));

        // One in another window isn't the page that was seen, which was closed.
        Assert.Null(Decide([], seen, [Tab("Mail"), Tab("Song - Cats", window: 2)]));
        Assert.Null(Decide([], null, [Tab("Song - Cats")]));
    }
#endif
}
