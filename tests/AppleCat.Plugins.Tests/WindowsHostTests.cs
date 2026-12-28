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

using NowPlaying;

namespace AppleCat.Plugins.Tests;

public sealed class WindowsHostTests
{
    private static readonly Dictionary<uint, (string Name, uint Parent)> Programs = new()
    {
        [1] = ("explorer.exe", 0),
        [10] = ("Podcasts.exe", 1),
        [11] = ("msedgewebview2.exe", 10),
        [12] = ("msedgewebview2.exe", 11),
        [20] = ("Chat.exe", 1),
        [21] = ("msedgewebview2.exe", 20),
        [30] = ("msedgewebview2.exe", 99),
        [40] = ("msedgewebview2.exe", 41),
        [41] = ("msedgewebview2.exe", 40),
    };

    [Theory]
    [InlineData(12u, 10u)]
    [InlineData(21u, 20u)]
    [InlineData(20u, 20u)]
    [InlineData(30u, null)]
    [InlineData(40u, null)]
    [InlineData(77u, null)]
    public void The_app_that_shows_a_page_is_found(uint id, uint? host) => Assert.Equal(host, WindowsHosts.HostOf(Programs, id));

    [Fact]
    public void With_several_apps_none_is_guessed()
    {
        Assert.Equal(10u, WindowsHosts.Choose(Programs, [11, 12]));
        Assert.Null(WindowsHosts.Choose(Programs, [12, 21]));
        Assert.Null(WindowsHosts.Choose(Programs, []));
        Assert.True(WindowsHosts.IsPart("MSEdgeWebView2.exe"));
        Assert.False(WindowsHosts.IsPart("MSEdge"));
    }

    /// <summary>The volume of a site that is an app is read and changed at its browser.</summary>
    [Theory]
    [InlineData("YouTube Music", "Brave", "Brave")]
    [InlineData("Spotify", "", "spotify")]
    [InlineData("Spotify", "Brave", "Brave")]
    [InlineData("Spotify", "Edge", "")]
    [InlineData("Brave", "308046B0AF4A39CB", "Brave")]
    [InlineData("foobar2000", "", "")]
    public void Volumes_have_the_name_of_the_program(string player, string browser, string mixer) =>
        Assert.Equal(mixer, media::MediaControl.Players.MixerName(new media::NowPlaying.Playing("Song", player) { Browser = browser }, ["spotify", "Brave"]), ignoreCase: true);

    /// <summary>This program isn't a part of another, so it is its own.</summary>
    [Fact]
    public void Windows_tells_which_programs_run() => Assert.NotEqual("", WindowsHosts.Of((uint)Environment.ProcessId));
}
