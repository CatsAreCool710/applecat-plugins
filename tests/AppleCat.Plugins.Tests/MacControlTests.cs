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

/// <summary>Controls made up players of a Mac.</summary>
public sealed class MacControlTests
{
    private sealed class Programs(params string[] names) : IMacPrograms
    {
        public MacConsent Consent { get; set; } = MacConsent.Unknown;

        public MacConsent Answer { get; init; } = MacConsent.Given;

        public Dictionary<string, object> Its { get; } = new()
        {
            ["pPlS"] = new MacCode("kPSP"),
            ["pVol"] = 40L,
            ["pnam/pTrk"] = "Purr",
            ["pArt/pTrk"] = "The Cats",
            ["pDur/pTrk"] = 200.0,
            ["pPos"] = 10.0,
            ["pMut"] = false,
            ["AAPL"] = true,
            ["AANA"] = "Meow.mp3",
            ["AADU"] = 100L,
            ["AACT"] = 50L,
            ["AAAV"] = 256L,
            ["pnam/docu:1"] = "Cat.mov",
            ["play/docu:1"] = true,
            ["volu/docu:1"] = 1.0,
            ["durn/docu:1"] = 60.0,
            ["rate/docu:1"] = 1.0,
        };

        public List<string> Told { get; } = [];

        public IReadOnlyList<MacProgram> Running(IReadOnlyCollection<string> wanted) => [.. names.Where(wanted.Contains).Select(n => new MacProgram(1, n))];

        public IReadOnlyList<MacProgram> Heard(IReadOnlyList<MacProgram> of) => [];

        public IReadOnlyList<MacProgram> InFront(IReadOnlyList<MacProgram> of) => of;

        public DateTimeOffset? StartedAt(MacProgram program) => null;

        public MacConsent ConsentOf(MacProgram program, bool asks) => Consent = asks && Consent == MacConsent.Unknown ? Answer : Consent;

        public object? Ask(MacProgram program, string what) => Its.GetValueOrDefault(what);

        public bool Tell(MacProgram program, string deed, string with = "")
        {
            Told.Add($"{deed} {with}".Trim());
            return true;
        }

        public bool Change(MacProgram program, string what, object to)
        {
            Told.Add(FormattableString.Invariant($"{what} {to}"));
            return true;
        }
    }

    private static async Task<List<string>> Run(Programs programs, params string[] commands)
    {
        using var controls = new MacControls(programs);
        var media = new MediaCommands(controls.FindAsync, TimeSpan.Zero, TimeSpan.Zero, controls.WhyNot);
        var answers = new List<string>();
        foreach (var command in commands)
        {
            answers.Add((await media.RunAsync(command, new())).Text);
        }

        return answers;
    }

    [Fact]
    public async Task Each_player_is_told_in_its_own_words()
    {
        var music = new Programs("Music");
        Assert.Equal(
            ["Paused", "Next track", "Stopped", "1:30 of 3:20", "Volume 50%", "Muted", "Shuffle on", "Repeat track", "Apple Music doesn't let other programs change its speed", "Paused"],
            await Run(music, "pause", "next", "stop", "seek 1:30", "volume up", "mute", "shuffle on", "repeat track", "speed 2", "pause -player music"));
        Assert.Equal(["hookPaus", "hookNext", "hookStop", "pPos 90", "pVol 50", "pMut True", "pShE True", "pRpt kRp1", "hookPaus"], music.Told);

        var spotify = new Programs("Spotify");
        Assert.Equal(["Next track", "Previous track", "Spotify can't be stopped from here", "Muted", "Repeat all", "Spotify only has repeat off and all"], await Run(spotify, "next", "prev", "stop", "mute", "repeat all", "repeat track"));
        Assert.Equal(["spfyNext", "spfyPrev", "pVol 0", "pRep True"], spotify.Told);

        var vlc = new Programs("VLC");
        Assert.Equal(["Playing already: Meow", "Paused", "1:00 of 1:40", "Volume 25%"], await Run(vlc, "play", "pause", "forward", "volume 25"));
        Assert.Equal(["VLC#VLC1", "AACT 60", "AAAV 64"], vlc.Told);

        var film = new Programs("QuickTime Player");
        Assert.Equal(["Paused", "0:30 of 1:00", "Volume 50%", "Speed 1.5", "QuickTime Player has no next track, or doesn't let other programs go there"], await Run(film, "pause", "seek 50%", "volume 50", "speed 1.5", "next"));
        Assert.Equal(["MVWRpaus docu:1", "time/docu:1 30", "volu/docu:1 0.5", "rate/docu:1 1.5"], film.Told);
    }

    [Fact]
    public async Task Repeat_goes_only_through_what_a_player_has()
    {
        async Task Goes(string player, string what, (object Value, string Answer)[] steps)
        {
            var programs = new Programs(player);
            foreach (var (value, answer) in steps)
            {
                programs.Its[what] = value;
                Assert.Equal([answer], await Run(programs, "repeat"));
            }
        }

        await Goes("Spotify", "pRep", [(false, "Repeat all"), (true, "Repeat off"), (false, "Repeat all")]);
        await Goes("QuickTime Player", "loop/docu:1", [(false, "Repeat track"), (true, "Repeat off"), (false, "Repeat track")]);
        await Goes("Music", "pRpt", [(new MacCode("kRpO"), "Repeat all"), (new MacCode("kAll"), "Repeat track"), (new MacCode("kRp1"), "Repeat off")]);

        var film = new Programs("QuickTime Player");
        Assert.Equal(["Repeat track", "QuickTime Player only has repeat off and track", "Repeat off", "Repeat is off, track or all"], await Run(film, "repeat on", "repeat all", "repeat off", "repeat twice"));
        Assert.Equal(["loop/docu:1 True", "loop/docu:1 False"], film.Told);
        Assert.Equal(["VLC doesn't let other programs change repeat"], await Run(new Programs("VLC"), "repeat track"));
    }

    [Fact]
    public async Task A_refusal_is_told_in_words()
    {
        const string Refused = "macOS doesn't let AppleCat ask Spotify. You can change that in System Settings, Privacy & Security, Automation";
        var programs = new Programs("Spotify") { Answer = MacConsent.Refused };
        Assert.Equal([Refused, Refused, Refused, Refused, "VLC isn't open"], await Run(programs, "", "list", "next -player spotify", "use spotify", "next -player VLC"));
        Assert.Empty(programs.Told);
        Assert.Equal(["No player is open"], await Run(new Programs(), "next"));
    }
}
