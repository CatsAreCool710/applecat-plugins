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

using AppleCat.Core;
using AppleCat.Core.Tests;
using Microsoft.Extensions.Time.Testing;
using NowPlaying;
using SystemInfo;

namespace AppleCat.Plugins.Tests;

/// <summary>Made up answers of a Mac and its programs. No program is asked anything here.</summary>
public sealed class MacTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    // ---- Players.

    private sealed class Programs(params string[] names) : IMacPrograms
    {
        public Dictionary<string, object> Its { get; } = [];

        public Dictionary<string, MacConsent> Consent { get; } = [];

        /// <summary>Whom the user was asked about, and what they answer to that.</summary>
        public List<string> Asked { get; } = [];

        public MacConsent Answer { get; set; } = MacConsent.Given;

        public List<string> Told { get; } = [];

        public string Loud { get; set; } = "";

        /// <summary>What happens on the Mac right after a question was answered.</summary>
        public Action<string>? After { get; set; }

        public IReadOnlyList<MacProgram> Running(IReadOnlyCollection<string> wanted) => [.. names.Where(wanted.Contains).Select((n, i) => new MacProgram(i + 1, n))];

        public IReadOnlyList<MacProgram> Heard(IReadOnlyList<MacProgram> of) => [.. of.Where(p => p.Name == Loud)];

        /// <summary>Those that have a window on the screen, the one used last first. All of them when this isn't set.</summary>
        public string[]? Front { get; set; }

        public IReadOnlyList<MacProgram> InFront(IReadOnlyList<MacProgram> of) => Front is null ? of : [.. Front.Select(f => of.FirstOrDefault(p => p.Name == f)).OfType<MacProgram>()];

        public DateTimeOffset? StartedAt(MacProgram program) => null;

        public MacConsent ConsentOf(MacProgram program, bool asks)
        {
            var now = Consent.GetValueOrDefault(program.Name, MacConsent.Given);
            if (asks && now == MacConsent.Unknown)
            {
                Asked.Add(program.Name);
                Consent[program.Name] = now = Answer;
            }

            return now;
        }

        public object? Ask(MacProgram program, string what)
        {
            Assert.Equal(MacConsent.Given, ConsentOf(program, asks: false));
            var answer = Its.GetValueOrDefault($"{program.Name} {what}") ?? Its.GetValueOrDefault(what);
            After?.Invoke(what);
            return answer;
        }

        public bool Tell(MacProgram program, string deed, string with = "")
        {
            Told.Add($"{program.Name} {deed} {with}".Trim());
            return true;
        }

        public bool Change(MacProgram program, string what, object to)
        {
            Told.Add($"{program.Name} {what} {to}");
            return true;
        }
    }

    private static readonly TimeSpan _patience = TimeSpan.FromMinutes(1);

    private static async Task<IReadOnlyList<Playing>> Find(Programs programs, Func<MacProgram, Announced?>? news = null, bool takesStopped = false) =>
        [.. (await new MacPlayers(programs, news ?? (static _ => null)).FindAsync(takesStopped, _patience)).Select(p => p.Its)];

    [Fact]
    public async Task Music_tells_all_that_it_knows()
    {
        var programs = new Programs("Music")
        {
            Its =
            {
                ["pPlS"] = new MacCode("kPSP"), ["pVol"] = 40L, ["pMut"] = false, ["pPos"] = 83.4, ["pShE"] = true, ["pRpt"] = new MacCode("kAll"),
                ["pnam/pTrk"] = "Purr", ["pArt/pTrk"] = "The Cats", ["pAlb/pTrk"] = "Nine Lives", ["pDur/pTrk"] = 225.0, ["pMdK/pTrk"] = new MacCode("kMdS"), ["pTrN/pTrk"] = 3L, ["pTrC/pTrk"] = 12L,
                ["pDsN/pTrk"] = 1L, ["pAlA/pTrk"] = "Cats", ["pYr /pTrk"] = 1999L, ["pGen/pTrk"] = "Jazz", ["pCmp/pTrk"] = "Tom", ["pBRt/pTrk"] = 256L, ["pSRt/pTrk"] = 44100L, ["pBPM/pTrk"] = 90L, ["pCmt/pTrk"] = "Loud",
            },
        };
        Assert.Equal([new("Purr", "Apple Music")
        {
            Artist = "The Cats", Album = "Nine Lives", AlbumArtist = "Cats", Composer = "Tom", Genre = "Jazz", Year = 1999, Number = 3, Count = 12, Disc = 1, Length = TimeSpan.FromSeconds(225),
            Position = TimeSpan.FromSeconds(83.4), Volume = 40, IsShuffled = true, Repeat = "repeat all", Bitrate = 256, SampleRate = 44100, Beats = 90, Comment = "Loud", Type = "music",
        }], await Find(programs));

        // It answers nothing about a song that isn't in the library, but it has announced it.
        programs.Its.Remove("pnam/pTrk");
        var told = Assert.Single(await Find(programs, static _ => new(new("Streamed", "Apple Music") { Artist = "The Dogs", Length = TimeSpan.FromMinutes(3) }, IsOver: true)));
        Assert.Equal(("The Dogs - Streamed", TimeSpan.FromSeconds(83.4), true, 40), (told.Track, told.Position, told.IsPlaying, told.Volume));
        Assert.Empty(await Find(programs));

        programs.Its["pPlS"] = new MacCode("kPSS");
        Assert.Empty(await Find(programs));
        Assert.Equal(("", false), (Assert.Single(await Find(programs, takesStopped: true)).Title, Assert.Single(await Find(programs, takesStopped: true)).IsPlaying));
    }

    [Fact]
    public async Task Every_player_is_asked_in_its_own_words()
    {
        var programs = new Programs("Spotify", "VLC", "TV", "QuickTime Player")
        {
            Its =
            {
                ["Spotify pPlS"] = new MacCode("kPSp"), ["Spotify pVol"] = 0L, ["Spotify pnam/pTrk"] = "Purr", ["Spotify pArt/pTrk"] = "The Cats", ["Spotify pDur/pTrk"] = 200000L, ["Spotify pPos"] = 10.0,
                ["Spotify pShu"] = true, ["Spotify pRep"] = true, ["Spotify spur/pTrk"] = "spotify:track:4uLU6hMCjMI75M1A2tKUQC",
                ["VLC AAPL"] = true, ["VLC AANA"] = "The Cats - Meow.mp3", ["VLC AADU"] = 100L, ["VLC AACT"] = 50L, ["VLC AAAV"] = 128L, ["VLC AAMU"] = true,
                ["TV pPlS"] = new MacCode("kPSP"), ["TV pnam/pTrk"] = "The Mouse", ["TV pShw/pTrk"] = "Nine Lives", ["TV pEpN/pTrk"] = 4L, ["TV pSeN/pTrk"] = 2L,
                ["QuickTime Player pnam/docu:1"] = "My_cat.mov", ["QuickTime Player play/docu:1"] = true, ["QuickTime Player durn/docu:1"] = 12.5, ["QuickTime Player time/docu:1"] = 1.5,
                ["QuickTime Player volu/docu:1"] = 0.5, ["QuickTime Player rate/docu:1"] = 2.0, ["QuickTime Player loop/docu:1"] = true,
            },
        };
        Assert.Equal(
            [
                new("My cat", "QuickTime Player") { Type = "video", IsFileName = true, Length = TimeSpan.FromSeconds(12.5), Position = TimeSpan.FromSeconds(1.5), Volume = 50, Speed = 2, Repeat = "repeat track" },
                new("Purr", "Spotify")
                {
                    Artist = "The Cats", Length = TimeSpan.FromSeconds(200), Position = TimeSpan.FromSeconds(10), Volume = 0, IsPlaying = false, IsShuffled = true, Repeat = "repeat all", Type = "music",
                    Address = "https://open.spotify.com/track/4uLU6hMCjMI75M1A2tKUQC",
                },
                new("The Mouse", "Apple TV") { Artist = "Nine Lives", Number = 4, Disc = 2, Type = "video" },
                new("Meow", "VLC") { Artist = "The Cats", Length = TimeSpan.FromSeconds(100), Position = TimeSpan.FromSeconds(50), Volume = 50, Type = "music", IsFileName = true },
            ],
            await Find(programs));
        Assert.Equal(("", ""), (MacPlayers.SpotifyAddress("spotify:local:The+Cats:::200"), MacPlayers.SpotifyAddress("spotify:ad:000")));
    }

    [Fact]
    public void Turning_announcements_on_while_checking_a_saved_setting_still_asks() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var asks = 0;
        var plugin = new NowPlayingPlugin
        {
            IsMac = true,
            AskPlayers = static () => Task.FromResult<IReadOnlyList<Playing>>([]),
            AllowPlayers = () =>
            {
                asks++;
                return Task.CompletedTask;
            },
            WhyNot = () =>
            {
                started.TrySetResult();
                return ready.Task.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken) ? "No permission" : "Too late";
            },
        };
        var it = Apart.Start(t, plugin);
        var chat = t.Network.OpenChat("ann");
        var option = it.SettingsOf(chat).Single(s => s.Name == "announce");
        try
        {
            Assert.Null(await plugin.StatusAsync(it, () => ""));
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.Equal(0, asks);
            Assert.Null(it.Change(option, chat, "on"));
        }
        finally
        {
            ready.SetResult();
        }

        await t.Until(() => t.Listener.Said.Any(s => s.Contains("No permission", StringComparison.Ordinal)), "the answer about permission");
        Assert.Equal(1, asks);
        Assert.Single(t.Listener.Said, s => s.Contains("/np", StringComparison.Ordinal));
    });

    [Theory]
    [InlineData("announce")]
    [InlineData("statusbar")]
    public void Turning_on_a_setting_asks_about_the_players_once(string setting) => OneThread.Run(async () =>
    {
        var programs = new Programs("Music") { Consent = { ["Music"] = MacConsent.Unknown }, Answer = MacConsent.Refused };
        var players = new MacPlayers(programs, static _ => null);
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var t = new TestApp(clock: clock, folder: Path.Combine(_folder, "data"));
        var asked = 0;
        var plugin = new NowPlayingPlugin
        {
            IsMac = true,
            AskPlayers = static () => Task.FromResult<IReadOnlyList<Playing>>([]),
            AllowPlayers = async () =>
            {
                Interlocked.Increment(ref asked);
                await players.AllowAsync();
            },
            WhyNot = () => players.WhyNot(),
        };
        var it = Apart.Start(t, plugin);
        var chat = t.Network.OpenChat("ann");
        t.App.Current = chat;
        Assert.Empty(programs.Asked);
        if (setting == "announce")
        {
            var option = it.SettingsOf(chat).Single(s => s.Name == setting);
            Assert.Null(it.Change(option, chat, "on"));
        }
        else
        {
            Assert.True(await Commands.TypedAsync(t.App, chat, "/set standin.statusbar on"));
        }

        Assert.Equal(1, asked);
        await t.Until(() => t.Listener.Said.Any(s => s.Contains("/np", StringComparison.Ordinal)), "the reason to ask again");
        for (var i = 0; i < 5; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(6));
            t.App.Tick();
        }

        Assert.Single(t.Listener.Said, s => s.Contains("/np", StringComparison.Ordinal));
        Assert.Equal(["Music"], programs.Asked);
        Assert.Equal(1, asked);
    });

    [Fact]
    public async Task Nobody_is_asked_until_the_user_wants_to_know()
    {
        var programs = new Programs("Music", "Spotify", "VLC") { Consent = { ["Music"] = MacConsent.Unknown, ["Spotify"] = MacConsent.Refused } };
        var players = new MacPlayers(programs, static p => p.Name == "Spotify" ? new(new("Purr", "Spotify")) : null);

        // What a player announces needs no permission.
        Assert.Equal("Purr", Assert.Single(await players.FindAsync(false, _patience)).Its.Title);
        Assert.Empty(programs.Asked);
        Assert.Contains("ask Spotify", players.WhyNot(), StringComparison.Ordinal);
        Assert.Contains("Privacy & Security, Automation", players.WhyNot("spot"), StringComparison.Ordinal);
        Assert.Contains("may ask Apple Music", players.WhyNot("music"), StringComparison.Ordinal);
        Assert.Equal("", players.WhyNot("VLC"));

        programs.Answer = MacConsent.Refused;
        await players.AllowAsync();
        await players.AllowAsync();
        Assert.Equal(["Music"], programs.Asked);
        Assert.Contains("Apple Music and Spotify", players.WhyNot(), StringComparison.Ordinal);
    }

    [Fact]
    public void An_announcement_is_read()
    {
        const string Spotify = """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0"><dict><key>Album</key><string>Nine Lives</string><key>Artist</key><string>Cats &amp; Dogs</string><key>Duration</key><integer>200000</integer><key>Has Artwork</key><true/>
            <key>Name</key><string>Purr</string><key>Playback Position</key><real>10.5</real><key>Player State</key><string>Playing</string><key>Track ID</key><string>spotify:track:abc123</string></dict></plist>
            """;
        var its = MacNews.Read("Spotify", Spotify)!;
        Assert.Equal(new("Purr", "Spotify")
        {
            Artist = "Cats & Dogs",
            Album = "Nine Lives",
            Length = TimeSpan.FromSeconds(200),
            Position = TimeSpan.FromSeconds(10.5),
            Type = "music",
            Address = "https://open.spotify.com/track/abc123",
        }, its);
        Assert.Equal(("", false), MacNews.Read("Music", "<plist><dict><key>Player State</key><string>Stopped</string><key>Name</key><string>Purr</string></dict></plist>") is { } end ? (end.Title, end.IsPlaying) : default);
        Assert.Null(MacNews.Read("Music", ""));
        Assert.Null(MacNews.Read("Music", "<plist><dict><key>Name</key></dict></plist>"));
    }

    [Fact]
    public async Task An_announcement_is_forgotten_when_it_can_not_be_right_any_more()
    {
        var its = new Playing("Purr", "Spotify") { Length = TimeSpan.FromSeconds(200), Position = TimeSpan.FromSeconds(10) };
        var at = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        var started = at.AddHours(-1);
        Announced? After(double seconds, Playing? its_ = null) => MacNews.Now(its_ ?? its, at, started, at.AddSeconds(seconds));
        Assert.Equal((TimeSpan.FromSeconds(70), false), After(60) is { } now ? (now.Its.Position, now.IsOver) : default);

        // The next one is announced a moment after the end. When it isn't, the player was closed or broke down.
        Assert.Equal((its.Length, false), After(195) is { } end ? (end.Its.Position, end.IsOver) : default);
        Assert.Equal((its.Length, true), After(300) is { } over ? (over.Its.Position, over.IsOver) : default);

        // Music doesn't tell where it is, and a station not how long it is.
        Assert.Equal((TimeSpan.Zero, true), After(300, its with { Position = TimeSpan.Zero }) is { } unknown ? (unknown.Its.Position, unknown.IsOver) : default);
        Assert.Equal((false, true), (After(500, its with { Length = TimeSpan.Zero })!.IsOver, After(700, its with { Length = TimeSpan.Zero })!.IsOver));
        Assert.False(After(9000, its with { IsPlaying = false })!.IsOver);

        // It was opened again after that, or nobody knows when.
        Assert.Null(MacNews.Now(its, at, at.AddSeconds(30), at.AddSeconds(60)));
        Assert.Null(MacNews.Now(its with { IsPlaying = false }, at, at.AddSeconds(30), at.AddSeconds(60)));
        Assert.Null(MacNews.Now(its, at, null, at.AddSeconds(60)));

        var programs = new Programs("Spotify") { Consent = { ["Spotify"] = MacConsent.Refused } };
        Assert.Single(await Find(programs, p => After(60)));
        Assert.Empty(await Find(programs, p => After(300)));
        Assert.Empty(await Find(programs, static _ => null));
    }

    [Fact]
    public void What_a_slow_command_did_not_tell_yet_is_asked_again()
    {
        var time = new SlowClock();
        var (answers, count) = (new Queue<string>(["", "Apple M4", "another"]), 0);
        var model = SystemInfo.Remembered.Once(() =>
        {
            count++;
            return answers.Dequeue();
        }, time);
        Assert.Equal(("", "", 1), (model(), model(), count));
        time.Now += TimeSpan.FromSeconds(6);
        Assert.Equal(("Apple M4", "Apple M4"), (model(), model()));
        time.Now += TimeSpan.FromHours(1);
        Assert.Equal(("Apple M4", 2), (model(), count));
    }

    private sealed class SlowClock : TimeProvider
    {
        public TimeSpan Now { get; set; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Now.Ticks;
    }

    // ---- Browsers.

    [Fact]
    public void Private_windows_are_never_looked_into()
    {
        var programs = new Programs("Google Chrome", "Safari")
        {
            Its =
            {
                ["Google Chrome ID  /cwin:all"] = new List<object?> { "1", "2", "3" }, ["Google Chrome mode/cwin:all"] = new List<object?> { "normal", "incognito", null },
                ["pnam/CrTb:all/cwin:1"] = new List<object?> { "Cats", "Dogs" }, ["URL /CrTb:all/cwin:1"] = new List<object?> { "https://example.org/cats", "https://example.org/dogs" }, ["acTI/cwin:1"] = 2L,
                ["pnam/CrTb:all/cwin:2"] = new List<object?> { "Secret" }, ["URL /CrTb:all/cwin:2"] = new List<object?> { "https://example.org/secret" },
                ["ID  /cwin:all"] = 77L, ["pnam/bTab:all/cwin:1"] = "Birds", ["pURL/bTab:all/cwin:1"] = "https://example.org/birds", ["pidx/cTab/cwin:1"] = 1L,
            },
        };
        var pages = new MacPages(programs);
        Page[] chrome =
        [
            new("Cats", "https://example.org/cats", "Chrome", 0, false, false, false), new("Dogs", "https://example.org/dogs", "Chrome", 0, true, false, false),
            new("", "", "Chrome", 1, true, false, true), new("", "", "Chrome", 2, true, false, true),
        ];
        Assert.Equal(chrome, pages.All(takesSafari: false, []).Pages);

        // Safari doesn't tell which are private, so it is only there when the user wants that.
        Assert.Equal([.. chrome, new("Birds", "https://example.org/birds", "Safari", 3, true, false, false)], pages.All(takesSafari: true, []).Pages);

        programs.Consent["Google Chrome"] = MacConsent.Unknown;
        Assert.Empty(pages.All(takesSafari: false, []).Pages);
        Assert.Empty(programs.Asked);
    }

    [Fact]
    public void What_a_browser_plays_is_only_told_when_it_is_certain()
    {
        static Page Tab(string title, string address, bool isPrivate = false) => new(title, address, "Brave", 0, false, false, isPrivate);
        var video = Tab("(3) Cats at night - YouTube", "https://www.youtube.com/watch?v=abc&t=5");
        var home = Tab("YouTube", "https://www.youtube.com/");
        Assert.Equal(new("Cats at night", "Brave") { Site = "YouTube", Address = "https://www.youtube.com/watch?v=abc" }, MacPages.Choose([Tab("New Tab", "chrome://newtab/"), video, Tab("", "about:blank")]));

        // The video can be paused, and any other page be what is heard.
        Assert.All(["https://example.org/news", "https://www.youtube.com/", "https://www.youtube.com/watch?v=def", "https://open.spotify.com/playlist/abc", "", "chrome-extension://abc/player.html"],
            address => Assert.Null(MacPages.Choose([video, Tab("Dogs", address)])));
        Assert.Null(MacPages.Choose([]));
        Assert.Null(MacPages.Choose([video with { IsPrivate = true }, home]));

        // It can be what is heard, and nobody may know that it is there.
        Assert.Null(MacPages.Choose([video, Tab("", "", isPrivate: true)]));

        // Pages about songs and videos play nothing.
        Assert.All(["https://www.youtube.com/@cats", "https://studio.youtube.com/video/abc/edit", "https://www.netflix.com/browse", "https://www.twitch.tv/directory", "https://www.reddit.com/r/cats", "https://www.bbc.co.uk/news",
            "https://vimeo.com/features", "https://ann.bandcamp.com/album/cats"], address => Assert.Null(MacPages.Choose([Tab("Cats", address)])));
        Assert.All(["https://www.netflix.com/watch/80100172", "https://www.twitch.tv/ann", "https://vimeo.com/12345", "https://ann.bandcamp.com/track/cats", "https://music.youtube.com/watch?v=abc", "https://www.youtube.com/shorts/abc"],
            address => Assert.NotNull(MacPages.Choose([Tab("Cats", address)])));

        var programs = new Programs("Brave Browser")
        {
            Its = { ["ID  /cwin:all"] = "1", ["mode/cwin:all"] = "normal", ["pnam/CrTb:all/cwin:1"] = video.Title, ["URL /CrTb:all/cwin:1"] = video.Address, ["acTI/cwin:1"] = 1L },
        };
        Assert.Empty(new MacPages(programs).Playing());
        programs.Loud = "Brave Browser";
        Assert.Equal("Cats at night", Assert.Single(new MacPages(programs).Playing()).Title);

        // The news are heard, and the video is paused.
        programs.Its["pnam/CrTb:all/cwin:1"] = new List<object?> { video.Title, "News" };
        programs.Its["URL /CrTb:all/cwin:1"] = new List<object?> { video.Address, "https://example.org/news" };
        Assert.Empty(new MacPages(programs).Playing());
        Assert.StartsWith("Brave plays something, but not what", new MacPages(programs).WhyNotHeard(), StringComparison.Ordinal);

        // A site that is an app of its own makes its sound in its browser.
        var withApp = new Programs("Brave Browser", "app_mode_loader") { Loud = "Brave Browser", Its = { ["ID  /cwin:all"] = "1", ["mode/cwin:all"] = "normal", ["pnam/CrTb:all/cwin:1"] = video.Title, ["URL /CrTb:all/cwin:1"] = video.Address, ["acTI/cwin:1"] = 1L } };
        Assert.Empty(new MacPages(withApp).Playing());
    }

    /// <summary>Browsers with one window that has one page, by the name of the program.</summary>
    private static Programs WithPages(params string[] names)
    {
        var programs = new Programs(names);
        foreach (var name in names)
        {
            (programs.Its[name + " ID  /cwin:all"], programs.Its[name + " mode/cwin:all"], programs.Its[name + " acTI/cwin:1"]) = ("1", "normal", 1L);
            (programs.Its[name + " pnam/CrTb:all/cwin:1"], programs.Its[name + " URL /CrTb:all/cwin:1"]) = ("Page of " + name, "https://example.org/page");
        }

        return programs;
    }

    [Fact]
    public void The_page_of_another_browser_is_not_taken_for_the_one_used_last()
    {
        var programs = WithPages("Google Chrome", "Brave Browser", "Safari", "firefox");
        var pages = new MacPages(programs);
        string Why(bool takesSafari = false, params string[] ignored) => pages.All(takesSafari, ignored).WhyNotLast;

        programs.Front = ["Brave Browser", "Google Chrome"];
        Assert.Equal(("Brave, Chrome", ""), (string.Join(", ", pages.All(false, []).Pages.Select(p => p.Browser)), Why()));

        // The user said no to Chrome, or nothing yet. Brave can still be read, for when they name it.
        programs.Front = ["Google Chrome", "Brave Browser"];
        foreach (var consent in new[] { MacConsent.Refused, MacConsent.Unknown, MacConsent.None })
        {
            programs.Consent["Google Chrome"] = consent;
            Assert.Equal("Brave", Assert.Single(pages.All(false, []).Pages).Browser);
            Assert.Contains("Chrome", Why(), StringComparison.Ordinal);
        }

        Assert.Equal("", Why(ignored: "chrome"));
        programs.Consent.Clear();

        // These can't be asked at all.
        programs.Front = ["firefox", "Brave Browser"];
        Assert.Equal(("Firefox doesn't tell its pages to other programs on the Mac", ""), (Why(), Why(ignored: "Firefox")));
        programs.Front = ["Safari", "Brave Browser"];
        Assert.StartsWith("Safari doesn't tell which of its windows are private", Why(), StringComparison.Ordinal);

        // It is busy and answers nothing.
        programs.Front = ["Google Chrome", "Brave Browser"];
        programs.Its.Remove("Google Chrome ID  /cwin:all");
        Assert.True(pages.All(false, []).Pages[0] is { Browser: "Chrome", IsUnsure: true, IsShown: true });
        programs.Its["Google Chrome ID  /cwin:all"] = new List<object?>();
        programs.Its["Google Chrome mode/cwin:all"] = new List<object?>();
        Assert.Equal("Chrome doesn't tell its page now", Why());

        // No window is on the screen, and any of them can have been the last.
        programs.Front = [];
        Assert.Equal("It isn't known which browser you used last", Why());
        var one = WithPages("Brave Browser");
        one.Front = [];
        Assert.Equal((1, ""), (new MacPages(one).All(false, []).Pages.Count, new MacPages(one).All(false, []).WhyNotLast));
        Assert.Equal("", new MacPages(WithPages()).All(false, []).WhyNotLast);

        programs.Consent["Google Chrome"] = MacConsent.Refused;
        Assert.Contains("ask Chrome", pages.WhyNot(false, [], "chrome"), StringComparison.Ordinal);
        Assert.StartsWith("Firefox doesn't tell", pages.WhyNot(false, [], "fire"), StringComparison.Ordinal);
        Assert.Equal(("", ""), (pages.WhyNot(false, [], "brave"), pages.WhyNot(false, [], "opera")));
    }

    [Fact]
    public void The_title_of_one_tab_never_goes_with_the_address_of_another()
    {
        var programs = new Programs("Google Chrome") { Its = { ["ID  /cwin:all"] = "1", ["mode/cwin:all"] = "normal", ["acTI/cwin:1"] = 1L } };
        void Tabs(params string[] names) => (programs.Its["pnam/CrTb:all/cwin:1"], programs.Its["URL /CrTb:all/cwin:1"]) =
            (names.Select(object? (n) => n).ToList(), names.Select(object? (n) => "https://example.org/" + n).ToList());
        IReadOnlyList<Page> Read(string after, bool isOnce, params string[] then)
        {
            Tabs("cats", "dogs");
            var isDone = false;
            programs.After = what =>
            {
                if (what.StartsWith(after, StringComparison.Ordinal) && !(isDone && isOnce))
                {
                    Tabs(isDone ? ["cats", "dogs"] : then);
                    isDone = !isDone || isOnce;
                }
            };
            return new MacPages(programs).All(false, []).Pages;
        }

        // Moved, closed, opened, and gone to another page, after each of the questions. The second time it all fits.
        foreach (var after in new[] { "URL ", "pnam", "acTI" })
        {
            foreach (var then in new string[][] { ["dogs", "cats"], ["dogs"], ["birds", "cats", "dogs"], ["birds", "dogs"] })
            {
                Assert.Equal(then.Select((n, i) => new Page(n, "https://example.org/" + n, "Chrome", 0, i == 0, false, false)), Read(after, true, then));
            }
        }

        // It never stays the same, so nothing is known of it.
        Assert.Equal([new("", "", "Chrome", 0, true, false, true) { IsUnsure = true }], Read("pnam", false, "dogs", "cats"));

        // No answer to one of the questions is no reason to go by the others.
        programs.After = null;
        Tabs("cats");
        programs.Its.Remove("acTI/cwin:1");
        Assert.True(Assert.Single(new MacPages(programs).All(false, []).Pages).IsUnsure);
        programs.Its["acTI/cwin:1"] = 1L;
        programs.Its.Remove("pnam/CrTb:all/cwin:1");
        Assert.True(Assert.Single(new MacPages(programs).All(false, []).Pages).IsUnsure);
    }

    [Fact]
    public void A_private_window_that_comes_to_the_front_meanwhile_is_not_read()
    {
        var programs = new Programs("Google Chrome");
        void Order(params string[] modes)
        {
            programs.Its["mode/cwin:all"] = modes.ToList<object?>();
            programs.Its["ID  /cwin:all"] = modes.Select(m => (object?)(m == "normal" ? "1" : "2")).ToList();
            for (var at = 1; at <= modes.Length; at++)
            {
                var name = modes[at - 1] == "normal" ? "cats" : "secret";
                (programs.Its[$"pnam/CrTb:all/cwin:{at}"], programs.Its[$"URL /CrTb:all/cwin:{at}"], programs.Its[$"acTI/cwin:{at}"]) = (new List<object?> { name }, new List<object?> { $"https://example.org/{name}" }, 1L);
            }
        }

        // It happens once, so the second time counts.
        Order("normal", "incognito");
        programs.After = what =>
        {
            if (what == "mode/cwin:all")
            {
                programs.After = null;
                Order("incognito", "normal");
            }
        };
        Assert.Equal([new("", "", "Chrome", 0, true, false, true), new("cats", "https://example.org/cats", "Chrome", 1, true, false, false)], new MacPages(programs).All(takesSafari: false, []).Pages);

        // It keeps happening, so only the browser is known.
        var isBehind = false;
        programs.After = what =>
        {
            if (what == "mode/cwin:all")
            {
                isBehind = !isBehind;
                Order(isBehind ? ["normal", "incognito"] : ["incognito", "normal"]);
            }
        };
        Assert.Equal([new("", "", "Chrome", 0, true, false, true) { IsUnsure = true }], new MacPages(programs).All(takesSafari: false, []).Pages);

        // Another window took the place of the first one. Both are of the same kind, but the numbers can't be trusted.
        programs.After = what =>
        {
            if (what.StartsWith("pnam", StringComparison.Ordinal))
            {
                programs.Its["ID  /cwin:all"] = new List<object?> { Guid.NewGuid().ToString(), "2" };
            }
        };
        Order("normal", "incognito");
        Assert.Equal([new("", "", "Chrome", 0, true, false, true) { IsUnsure = true }], new MacPages(programs).All(takesSafari: false, []).Pages);
    }

    // ---- The computer.

    private MacComputer Mac(Dictionary<string, string> answers)
    {
        string Answer(string command, string[] words) => answers.GetValueOrDefault($"{Name(command)} {string.Join(' ', words)}".Trim()) ?? answers.GetValueOrDefault(Name(command), "");

        // Those that are always in the same folder are asked for with it.
        static string Name(string command) => command.StartsWith("/usr/sbin/", StringComparison.Ordinal) ? command["/usr/sbin/".Length..] : command;
        return new(_folder, Answer, Answer);
    }

    [Fact]
    public void A_mac_tells_as_much_as_it_can()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "opt/homebrew/Cellar/cat"));
        Directory.CreateDirectory(Path.Combine(_folder, "opt/homebrew/Cellar/dog"));
        var started = DateTimeOffset.UtcNow.AddHours(-50).ToUnixTimeSeconds();
        var c = Mac(new()
        {
            ["sysctl"] = $"""
                kern.osproductversion: 26.6.2
                kern.osversion: 25G83
                kern.boottime: {"{"} sec = {started}, usec = 677895 {"}"} Sun Dec 27 16:43:08 2026
                machdep.cpu.brand_string: Apple M1
                hw.memsize: 17179869184
                hw.physicalcpu: 8
                hw.l1icachesize: 131072
                hw.l1dcachesize: 65536
                hw.l2cachesize: 4194304
                hw.perflevel0.physicalcpu: 4
                hw.perflevel0.l1icachesize: 196608
                hw.perflevel0.l1dcachesize: 131072
                hw.perflevel0.l2cachesize: 12582912
                hw.perflevel0.cpusperl2: 4
                hw.perflevel1.physicalcpu: 4
                hw.perflevel1.l1icachesize: 131072
                hw.perflevel1.l1dcachesize: 65536
                hw.perflevel1.l2cachesize: 4194304
                hw.perflevel1.cpusperl2: 4
                """,
            ["sysctl vm.loadavg"] = "vm.loadavg: { 1.30 1.52 1.83 }\n",
            ["sysctl vm.swapusage"] = "vm.swapusage: total = 2048.00M  used = 1024.00M  free = 1024.00M  (encrypted)\n",
            ["vm_stat"] = "Mach Virtual Memory Statistics: (page size of 16384 bytes)\nPages free:                                    75720.\nPages wired down:                             100000.\nPages purgeable:                               10000.\nAnonymous pages:                              300000.\nPages occupied by compressor:                  10000.\n",
            ["system_profiler -json SPHardwareDataType"] = """{"SPHardwareDataType":[{"boot_rom_version":"18000.161.10","machine_model":"MacBookAir10,1","machine_name":"MacBook Air"}]}""",
            ["system_profiler -json SPDisplaysDataType"] = """
                {"SPDisplaysDataType":[{"sppci_model":"Apple M1","sppci_cores":"8","spdisplays_ndrvs":[
                {"_name":"DELL U2723QE","_spdisplays_pixels":"3840 x 2160","_spdisplays_resolution":"1920 x 1080 @ 59.94Hz","spdisplays_online":"spdisplays_yes"},
                {"_name":"Color LCD","_spdisplays_pixels":"2880 x 1800","_spdisplays_resolution":"1440 x 900 @ 60.00Hz","spdisplays_connection_type":"spdisplays_internal","spdisplays_main":"spdisplays_yes","spdisplays_online":"spdisplays_yes","spdisplays_pixelresolution":"spdisplays_2560x1600Retina"}]}]}
                """,
            ["system_profiler -json SPMemoryDataType"] = """{"SPMemoryDataType":[{"dimm_manufacturer":"Hynix","dimm_type":"LPDDR4","SPMemoryDataType":"16 GB"}]}""",
            ["system_profiler -json SPNVMeDataType"] = """{"SPNVMeDataType":[{"_name":"Apple SSD Controller","_items":[{"_name":"APPLE SSD","device_model":"APPLE SSD AP0512Q","size_in_bytes":500277792768}]}]}""",
            ["system_profiler -json SPStorageDataType"] = """
                {"SPStorageDataType":[{"bsd_name":"disk3s1","mount_point":"/System/Volumes/Data","physical_drive":{"is_internal_disk":"yes"}},{"bsd_name":"disk3s3s1","mount_point":"/","physical_drive":{"is_internal_disk":"yes"}},
                {"bsd_name":"disk5s1","mount_point":"/Volumes/Work","physical_drive":{"is_internal_disk":"yes"}},{"bsd_name":"disk3s7","mount_point":"/Volumes/Cats","physical_drive":{"is_internal_disk":"yes"}},
                {"bsd_name":"disk9s1","mount_point":"/Volumes/Stick","physical_drive":{"is_internal_disk":"no"}}]}
                """,
            ["system_profiler -json SPAudioDataType"] = """{"SPAudioDataType":[{"_name":"coreaudio_device","_items":[{"_name":"Headphones","coreaudio_default_audio_output_device":"spaudio_yes"},{"_name":"Mic","coreaudio_default_audio_input_device":"spaudio_yes"}]}]}""",
            ["system_profiler -json SPPowerDataType"] = """{"SPPowerDataType":[{"_name":"spbattery_information","sppower_battery_health_info":{"sppower_battery_cycle_count":123,"sppower_battery_health_maximum_capacity":"83%"}},{"_name":"other"}]}""",
            ["ioreg"] = "\"PerformanceStatistics\" = {\"Alloc system memory\"=598081536,\"Device Utilization %\"=11,\"Renderer Utilization %\"=10}\n",
            ["defaults read -g AppleInterfaceStyle"] = "Dark\n",
            ["defaults read com.apple.universalaccess increaseContrast"] = "1\n",
            ["pmset -g batt"] = "Now drawing from 'Battery Power'\n -InternalBattery-0 (id=1)\t80%; discharging; 4:12 remaining present: true\n",
            ["pmset -g"] = "Currently in use:\n standby              1\n lowpowermode         1\n",
            ["networksetup"] = "\nHardware Port: Ethernet\nDevice: en1\n\nHardware Port: Wi-Fi\nDevice: en0\nEthernet Address: 00:00:00:00:00:00\n",
        });
        Assert.Equal(("macOS", "26.6.2", "Tahoe", "25G83"), (c.System, c.Release, c.Version, c.Build));
        Assert.Equal(("Apple MacBook Air (MacBookAir10,1)", "laptop", "18000.161.10"), (c.Model, c.Case, c.Firmware));
        Assert.Equal(("Apple M1", 8, 0.0, "1.30, 1.52, 1.83"), (c.Processor, c.Cores, c.Speed, c.LoadAverage()));
        Assert.Equal((4, 4), c.CoreKinds);
        Assert.Equal((2L << 20, 16L << 20, 0L), c.Caches);
        Assert.InRange(c.Up().TotalHours, 49.9, 50.1);
        Assert.Equal(["Apple M1 with 8 cores"], c.Graphics);
        Assert.Equal((0L, 11), (c.GraphicsMemory, c.GraphicsLoad()));
        Assert.Equal(["2560x1600 at 60 Hz", "3840x2160 at 60 Hz"], c.Screens());
        Assert.Equal(["built-in screen", "DELL U2723QE"], c.Monitors());
        Assert.Equal(("200%", "dark", "on", "Headphones", "Mic"), (c.Scale(), c.Theme(), c.Contrast(), c.Audio(), c.Microphone()));
        Assert.Equal(((16L << 30, (16L << 30) - (400000L * 16384)), (2L << 30, 1L << 30)), (c.Memory(), c.Swap()));
        Assert.Equal(("LPDDR4", "Hynix", 0), (c.MemoryKind, c.MemoryMaker, c.MemoryModules.Used));
        Assert.Equal([new("APPLE SSD AP0512Q", 500277792768, "NVMe SSD")], c.Disks());
        Assert.Equal(["/", "/Volumes/Cats", "/Volumes/Work"], c.Places());
        Assert.Equal([false, true, false], c.Places().Select(c.IsWithinAnother));
        Assert.Equal(new Battery(80, false, false) { Left = new TimeSpan(4, 12, 0), Health = 83, Cycles = 123 }, c.Battery());
        Assert.Equal(("low power", "2 (Homebrew)", true, false), (c.PowerPlan(), c.Packages(), c.IsWireless("en0"), c.IsWireless("en1")));
    }

    [Fact]
    public void A_mac_with_modules_and_a_processor_of_Intel_is_known_too()
    {
        var c = Mac(new()
        {
            ["sysctl"] = "machdep.cpu.brand_string: Intel(R) Core(TM) i7\nhw.physicalcpu: 4\nhw.cpufrequency: 2600000000\nhw.l1icachesize: 32768\nhw.l1dcachesize: 32768\nhw.l2cachesize: 262144\nhw.l3cachesize: 6291456\n",
            ["system_profiler -json SPDisplaysDataType"] = """{"SPDisplaysDataType":[{"sppci_model":"Radeon Pro","spdisplays_vram":"4 GB"},{"sppci_model":"Intel UHD","_spdisplays_vram":"1536 MB"}]}""",
            ["system_profiler -json SPMemoryDataType"] = """{"SPMemoryDataType":[{"_items":[{"dimm_size":"8 GB","dimm_type":"DDR4","dimm_speed":"2400 MHz","dimm_manufacturer":"0x80AD"},{"dimm_size":"empty","dimm_type":"empty"}]}]}""",
            ["pmset -g batt"] = "Now drawing from 'AC Power'\n -InternalBattery-0 (id=1)\t95%; charging; 0:40 remaining present: true\n",
        });
        Assert.Equal((2.6, (256L << 10, 1L << 20, 6L << 20), 4L << 30), (c.Speed, c.Caches, c.GraphicsMemory));
        Assert.Equal(("DDR4, 2400 MT/s", "", (1, 2)), (c.MemoryKind, c.MemoryMaker, c.MemoryModules));
        Assert.Equal(new Battery(95, true, true), c.Battery());

        var none = Mac([]);
        Assert.Equal((0, 0), none.CoreKinds);
        Assert.Equal(("", "", 0, "light", ""), (none.Release, none.Model, none.Cores, none.Theme(), none.PowerPlan()));
        Assert.Null(none.Battery());
        Assert.Equal(["/"], none.Places());
        Assert.Empty(none.Screens());
        Assert.Equal((0L, 0L), none.Memory());
    }

    // ---- What is written for the system. Its own library only reads it, and nothing is sent.

    [Fact]
    public void Questions_are_written_as_the_system_reads_them()
    {
        const string From = "'null'()";
        Assert.Equal($"'obj '{{form:'prop', want:type('prop'), seld:type('pnam'), from:'obj '{{form:'prop', want:type('prop'), seld:type('pTrk'), from:{From}}}}}", MacWords.Of("pnam/pTrk"));
        Assert.Equal($"'obj '{{form:'indx', want:type('cwin'), seld:2, from:{From}}}", MacWords.Of("cwin:2"));
        Assert.Throws<ArgumentException>(static () => MacWords.Value("text"));
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Only a Mac has the library.");

        foreach (var what in new[] { "pnam/pTrk", "pYr /pTrk", "URL /CrTb:all/cwin:1", "play/docu:1", "VLC#" })
        {
            Assert.StartsWith("'obj '{", MacPrograms.Printed(MacWords.Of(what)), StringComparison.Ordinal);
        }

        Assert.Contains("abso", MacPrograms.Printed(MacWords.Of("CrTb:all")), StringComparison.Ordinal);
        foreach (var value in new object[] { true, false, 12L, 2.5, new MacCode("kAll") })
        {
            Assert.Equal(value, MacPrograms.Read(MacWords.Value(value)));
        }

        // The text is Cats, and a type is what a missing value comes as.
        Assert.Equal(new List<object?> { "Cats", 3L, true, null, null, new MacCode("kPSP") }, MacPrograms.Read("['utxt'($4300610074007300$), 3, 'true'(), 'null'(), type('msng'), 'kPSP']"));
    }

    [Fact]
    public void A_mac_lists_its_own_programs_without_asking_them()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Only a Mac has them.");
        var programs = new MacPrograms();
        var finder = Assert.Single(programs.Running(["Finder"]));
        Assert.Empty(programs.Running(["There is no such app"]));
        Assert.All(programs.InFront([finder]), p => Assert.Equal(finder, p));
        Assert.InRange(programs.StartedAt(finder)!.Value, DateTimeOffset.UnixEpoch.AddYears(50), DateTimeOffset.UtcNow);
        Assert.InRange(programs.StartedAt(new(Environment.ProcessId, ""))!.Value, DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow);
        Assert.Null(programs.StartedAt(new(-1, "")));
        Assert.True(programs.Heard([finder]).Count <= 1);
        using var news = new MacNews();
        Assert.Null(news.Last("Music", DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void Each_listener_is_known_by_itself()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Only a Mac has announcements.");

        // Two plugins listen in one program, and what ends one of them goes by this. What is announced only comes to the main thread, which tests don't have.
        using var one = new MacNews([]);
        using var other = new MacNews([]);
        Assert.NotEqual(one.Observer, other.Observer);
    }
}
