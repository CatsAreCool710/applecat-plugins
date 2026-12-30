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

using media::MediaControl;
using media::NowPlaying;

namespace AppleCat.Plugins.Tests;

public sealed class MediaTests
{
    /// <summary>A player with two tracks, that does what it is told.</summary>
    private sealed class Pretend(string name) : IPlayer
    {
        private static readonly string[] _tracks = ["One", "Two"];

        public Playing Now { get; set; } = new("One", name) { Artist = "Ann", IsPlaying = true, Length = TimeSpan.FromSeconds(200), Position = TimeSpan.FromSeconds(60), Volume = 50 };

        public object Id { get; init; } = new();

        public bool IsMuted { get; private set; }

        public HashSet<Deed> Cannot { get; } = [];

        public IReadOnlyList<string> Repeats { get; init; } = IPlayer.AllRepeats;

        public bool Refuses { get; set; }

        public List<Order> Done { get; } = [];

        public bool Can(Deed deed) => !Cannot.Contains(deed);

        public Task<bool> DoAsync(Order order)
        {
            if (Refuses)
            {
                return Task.FromResult(false);
            }

            Done.Add(order);
            IsMuted = order.Deed == Deed.Mute ? order.IsOn : IsMuted;
            Now = order.Deed switch
            {
                Deed.Play => Now with { IsPlaying = true },
                Deed.Pause or Deed.Stop => Now with { IsPlaying = false },
                Deed.Next or Deed.Previous => Now with { Title = _tracks[1 - Array.IndexOf(_tracks, Now.Title)], Position = TimeSpan.Zero },
                Deed.Seek => Now with { Position = order.Time },
                Deed.Volume => Now with { Volume = order.Volume },
                Deed.Shuffle => Now with { IsShuffled = order.IsOn },
                Deed.Repeat => Now with { Repeat = order.Repeat == "off" ? "" : "repeat " + order.Repeat },
                Deed.Speed => Now with { Speed = order.Speed },
                _ => Now,
            };
            return Task.FromResult(true);
        }
    }

    private static MediaCommands With(params IPlayer[] players) =>
        new(() => Task.FromResult<IReadOnlyList<IPlayer>>(players), TimeSpan.FromMilliseconds(40), TimeSpan.FromMilliseconds(5));

    [Fact]
    public async Task A_player_does_what_it_is_told()
    {
        var its = new Pretend("Spotify");
        var media = With(its);
        async Task Says(string text, string answer, bool isDone = true)
        {
            var said = await media.RunAsync(text, new());
            Assert.Equal(answer, said.Text);
            Assert.Equal(isDone, said.IsDone);
        }

        await Says("", "Spotify, playing: Ann - One, 1:00 of 3:20, volume 50%");
        await Says("next", "Ann - Two");
        await Says("prev", "Ann - One");
        await Says("play", "Playing already: Ann - One");
        await Says("pause", "Paused");
        await Says("pause", "Paused already");
        await Says("Play", "Playing: Ann - One");
        await Says("toggle", "Paused");
        await Says("toggle", "Playing: Ann - One");
        await Says("seek 1:30", "1:30 of 3:20");
        await Says("forward", "1:40 of 3:20");
        await Says("back 30", "1:10 of 3:20");
        await Says("seek +5", "1:15 of 3:20");
        await Says("seek -5:00", "0:00 of 3:20");
        await Says("seek 50%", "1:40 of 3:20");
        await Says("forward 9:00", "3:20 of 3:20");
        await Says("seek soon", "That isn't a time. Type seconds, or minutes and seconds such as 1:30", false);
        await Says("volume", "Volume 50%");
        await Says("volume up", "Volume 60%");
        await Says("volume -5", "Volume 55%");
        await Says("volume 200", "The volume is a number from 0 to 100, up or down, or a change such as +5", false);
        await Says("volume 30%", "Volume 30%");
        await Says("mute", "Muted");
        await Says("volume", "Muted, volume 30%");
        await Says("mute", "Sound on");
        await Says("unmute", "The sound is on already");
        Assert.False(its.IsMuted);
        await Says("shuffle", "Shuffle on");
        await Says("shuffle off", "Shuffle off");
        await Says("repeat", "Repeat all");
        await Says("repeat", "Repeat track");
        await Says("repeat", "Repeat off");
        await Says("repeat one", "Repeat track");
        await Says("repeat twice", "Repeat is off, track or all", false);
        await Says("speed 1.5", "Speed 1.5");
        await Says("", "Spotify, playing: Ann - One, 3:20 of 3:20, volume 30%, repeat track, speed 1.5");
        await Says("speed normal", "Speed 1");
        await Says("speed 9", "The speed is a number from 0.25 to 4, such as 1.5, or normal", false);
        await Says("stop", "Stopped");
        Assert.StartsWith("/media doesn't know dance. Usage: /media [", (await media.RunAsync("dance", new())).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task It_says_what_a_player_cannot_do()
    {
        var its = new Pretend("Brave") { Cannot = { Deed.Next, Deed.Speed } };
        var media = With(its);
        Assert.Equal(new(false, "Brave has no next track, or doesn't let other programs go there"), await media.RunAsync("next", new()) with { Lines = [] });
        Assert.False((await media.RunAsync("speed 2", new())).IsDone);
        Assert.Empty(its.Done);
        its.Refuses = true;
        Assert.Equal("Brave didn't do that", (await media.RunAsync("prev", new())).Text);

        // Going forward from a place that it doesn't tell would go back to the start.
        its.Refuses = false;
        its.Now = its.Now with { Length = TimeSpan.Zero, Position = TimeSpan.Zero, Volume = null };
        Assert.Equal("Brave doesn't tell where in this it is", (await media.RunAsync("forward", new())).Text);
        Assert.False((await media.RunAsync("volume up", new())).IsDone);
        Assert.Empty(its.Done);
        Assert.Equal("No player is open", (await With().RunAsync("next", new())).Text);
        Assert.Equal("No player is open", (await media.RunAsync("next", new() { Ignored = ["brave"] })).Text);
    }

    [Theory]
    [InlineData("up", 125, "Volume 125%, that is the most from here")]
    [InlineData("+5", 125, "Volume 125%, that is the most from here")]
    [InlineData("down", 115, "Volume 115%")]
    [InlineData("80", 80, "Volume 80%")]
    public async Task A_player_can_be_louder_than_a_hundred_percent(string how, int level, string answer)
    {
        var its = new Pretend("VLC");
        its.Now = its.Now with { Volume = 125 };
        var said = await With(its).RunAsync("volume " + how, new());
        Assert.Equal(level, its.Now.Volume);
        Assert.Equal(answer, said.Text);
        Assert.Equal(level == 125, its.Done.Count == 0);
    }

#if WINDOWS
    [Theory]
    [InlineData("Winamp")]
    [InlineData("WACUP")]
    public async Task A_window_player_turns_repeat_on_and_off(string name)
    {
        IPlayer window = new WindowPlayer(0, 0, new("Song", name), false, "");
        var player = new Pretend(name) { Repeats = window.Repeats };
        var media = With(player);
        Assert.Equal("Repeat all", (await media.RunAsync("repeat", new())).Text);
        Assert.Equal("Repeat off", (await media.RunAsync("repeat", new())).Text);
        var answer = await media.RunAsync("repeat one", new());
        Assert.False(answer.IsDone);
        Assert.Equal(name + " only has repeat off and all", answer.Text);
    }
#endif

    [Fact]
    public async Task Two_players_with_the_same_name_keep_their_turn()
    {
        var first = new Pretend("Chrome");
        var second = new Pretend("Chrome");
        first.Now = first.Now with { IsPlaying = false, Title = "Two" };
        IPlayer[] players = [first, second];
        var media = With(players);
        Assert.True((await media.RunAsync("pause", new())).IsDone);
        Assert.True((await media.RunAsync("play", new())).IsDone);
        Assert.Empty(first.Done);
        Assert.Equal([Deed.Pause, Deed.Play], second.Done.Select(d => d.Deed));
        var list = await media.RunAsync("list", new());
        Assert.StartsWith("Chrome 2, playing", list.Lines[1], StringComparison.Ordinal);
        (players[0], players[1]) = (players[1], players[0]);
        Assert.Equal("Chrome 2", (await media.RunAsync("use Chrome 2", new())).Player);
        Assert.Equal("Paused, Chrome 2", (await media.RunAsync("pause -player \"Chrome 2\"", new())).Text);
        Assert.Equal("Playing: Ann - One, Chrome 2", (await media.RunAsync("play", new() { Player = "Chrome 2" })).Text);
        Assert.Empty(first.Done);
    }

    [Fact]
    public async Task The_right_player_is_chosen()
    {
        var (spotify, vlc) = (new Pretend("Spotify"), new Pretend("VLC"));
        spotify.Now = spotify.Now with { IsPlaying = false };
        var media = With(spotify, vlc);

        // The one that plays, which stays the one while it is paused.
        Assert.Equal("Paused, VLC", (await media.RunAsync("pause", new())).Text);
        Assert.Equal("Playing: Ann - One, VLC", (await media.RunAsync("toggle", new())).Text);
        Assert.Empty(spotify.Done);
        Assert.Equal("Playing: Ann - One, Spotify", (await media.RunAsync("play -player spot", new())).Text);
        Assert.Equal("Type the name of a player after -player. /media list has them", (await media.RunAsync("play -player", new())).Text);
        Assert.Equal("Paused, Spotify", (await media.RunAsync("pause", new() { Player = "Spotify" })).Text);
        Assert.Equal("Winamp isn't open. /media list has what is", (await media.RunAsync("next", new() { Player = "Winamp" })).Text);

        var list = await media.RunAsync("list", new());
        Assert.Equal("2 players listed", list.Text);
        Assert.StartsWith("VLC, playing: Ann - One", list.Lines[1], StringComparison.Ordinal);
        Assert.Equal("VLC", (await media.RunAsync("use vl", new())).Player);
        Assert.Equal("", (await media.RunAsync("use auto", new())).Player);
        Assert.Null((await media.RunAsync("use Winamp", new())).Player);
    }

    [Fact]
    public async Task What_is_heard_can_be_brief()
    {
        var its = new Pretend("mpv");
        Assert.Equal("Next track", (await With(its).RunAsync("next", new() { TellsTrack = false })).Text);

        // A player that never moves on doesn't keep it waiting.
        its.Now = its.Now with { Position = TimeSpan.Zero };
        var slow = new Pretend("mpv");
        var media = new MediaCommands(() => Task.FromResult<IReadOnlyList<IPlayer>>([new Stuck(slow.Now)]), TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(5));
        Assert.Equal("Next track", (await media.RunAsync("next", new())).Text);
    }

    private sealed class Stuck(Playing now) : IPlayer
    {
        public object Id => now.Player;

        public Playing Now => now;

        public bool IsMuted => false;

        public bool Can(Deed deed) => true;

        public Task<bool> DoAsync(Order order) => Task.FromResult(true);
    }

    [Theory]
    [InlineData("90", 90)]
    [InlineData("1:30", 90)]
    [InlineData("1:02:03", 3723)]
    [InlineData("", null)]
    [InlineData("-5", null)]
    [InlineData("1:2:3:4", null)]
    public void Times_are_understood(string text, int? seconds) => Assert.Equal(seconds, (int?)MediaCommands.ReadTime(text)?.TotalSeconds);
}
