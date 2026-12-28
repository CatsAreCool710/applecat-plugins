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

extern alias browser;

using AppleCat.Core;
using AppleCat.Core.Tests;
using browser::BrowserExtras;
using NowPlaying;
using Page = browser::NowPlaying.Page;
using Pages = browser::NowPlaying.WindowsPages;

namespace AppleCat.Plugins.Tests;

public sealed class WindowsBrowserTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-test-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData("Cats - YouTube", "Cats - YouTube", false)]
    [InlineData("Cats - YouTube - Audio playing", "Cats - YouTube", true)]
    [InlineData("Cats - YouTube - Audio playing - Memory usage - 120 MB", "Cats - YouTube", true)]
    [InlineData("Dogs - Memory usage - 16.7 MB", "Dogs", false)]
    public void A_tab_is_more_than_its_title(string name, string title, bool isHeard) => Assert.Equal((title, isHeard), Pages.Tidy(name));

    [Theory]
    [InlineData("Cats - YouTube - Google Chrome (Incognito)", true)]
    [InlineData("Cats - [InPrivate] - Microsoft Edge", true)]
    [InlineData("Cats \u2014 Mozilla Firefox Private Browsing", true)]
    [InlineData("Cats - YouTube - Brave (Private)", true)]
    [InlineData("Cats - YouTube - Google Chrome (Inkognito)", true)]
    [InlineData("Katzen \u2014 Mozilla Firefox Privater Modus", true)]
    [InlineData("Chats - Navigation priv\u00e9e - Brave (Priv\u00e9)", true)]
    [InlineData("Cats - YouTube - Google Chrome", false)]
    [InlineData("Cats - Google Chrome Beta", false)]
    [InlineData("Cats - Google Chrome - Ann", false)]
    [InlineData("Cats \u2014 Firefox Developer Edition", false)]
    [InlineData("Is Firefox good? \u2014 Mozilla Firefox", false)]
    [InlineData("My private garden - Brave", false)]
    public void Private_windows_are_known(string title, bool isPrivate) => Assert.Equal(isPrivate, Pages.IsPrivate(title));

    [Theory]
    [InlineData("example.org/cats?a=1", "https://example.org/cats?a=1")]
    [InlineData("http://example.org/", "http://example.org/")]
    [InlineData("cats and dogs", "")]
    [InlineData("cats", "")]
    [InlineData("C:/Users/ann/cats.html", "")]
    public void The_address_bar_leaves_some_out(string value, string address) => Assert.Equal(address, Pages.Typed(value));

    [Theory]
    [InlineData("https://example.org/a?id=5&utm_source=x&fbclid=1#part", "https://example.org/a?id=5#part")]
    [InlineData("https://www.youtube.com/watch?v=abc&si=me&t=5", "https://www.youtube.com/watch?v=abc&t=5")]
    [InlineData("https://example.org/reset?token=abc", null)]
    [InlineData("https://example.org/a?session_id=abc", null)]
    [InlineData("https://example.org/a?sessionid=abc", null)]
    [InlineData("https://example.org/a;jsessionid=abc?b=1", null)]
    [InlineData("https://example.org/a?x-auth-key=abc", null)]
    [InlineData("https://example.org/a?s=0123456789abcdef0123456789abcdef", null)]
    [InlineData("https://example.org/a?author=ann&title=some-long-name-of-a-page-from-2026", "https://example.org/a?author=ann&title=some-long-name-of-a-page-from-2026")]
    [InlineData("https://www.google.com/search?q=cats&ei=0123456789abcdef0123456789abcdef", "https://www.google.com/search?q=cats")]
    [InlineData("https://example.org/in#access_token=abc", null)]
    [InlineData("https://ann:pw@example.org/", null)]
    [InlineData("http://192.168.1.1/admin", null)]
    [InlineData("https://nas.local/", null)]
    [InlineData("about:config", null)]
    [InlineData("file:///C:/a.html", null)]
    [InlineData("", null)]
    public void Addresses_are_fit_to_tell_others(string address, string? told) => Assert.Equal(told, PageAddresses.Clean(address).Address);

    [Fact]
    public void Tells_the_page_and_lists_the_tabs() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        Assert.Equal(6, PluginTests.Install(t, typeof(BrowserExtrasPlugin), _folder).OwnSettings.Count);
        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/plugin unload BrowserExtras"));
        List<Page> pages =
        [
            new("Cats", "https://example.org/cats?utm_source=x", "Firefox", 0, true, false, false),
            new("Song - YouTube", "", "Brave", 1, true, true, false),
            new("Mail", "", "Brave", 1, false, false, false),
        ];
        var whyNotLast = "";
        var plugin = new BrowserExtrasPlugin { Ask = () => ([.. pages], whyNotLast) };

        // It runs in the place of a script here, so that it sees these and not the browsers that are really open.
        Assert.Null(t.App.Extensions.Save("standin", "") ?? t.App.Extensions.Load("standin", isPlugin: false));
        plugin.Start(t.App.Extensions.Find("standin")!);
        var here = t.Network.Open("#a", ConversationKind.Channel);
        t.App.Current = here;
        Assert.True(await Commands.TypedAsync(t.App, here, "/www -me"));
        Assert.EndsWith("is reading Cats https://example.org/cats in Firefox", t.App.Announcer.Last, StringComparison.Ordinal);
        Assert.Equal("example.org Firefox 3 tabs", Variables.Fill("$www.site $www.browser $www.tabs", t.Network));
        Assert.True(await Commands.TypedAsync(t.App, here, "/www brave title, browser -me"));
        Assert.EndsWith("Song - YouTube Brave", t.App.Announcer.Last, StringComparison.Ordinal);
        Assert.False(await Commands.TypedAsync(t.App, here, "/www brave link -me"));
        Assert.False(await Commands.TypedAsync(t.App, here, "/www opera"));
        Assert.Contains("Open are Firefox, Brave", t.App.Announcer.Last, StringComparison.Ordinal);
        Assert.False(await Commands.TypedAsync(t.App, here, "/www safari"));
        Assert.Contains("safari isn't open. Open are Firefox, Brave", t.App.Announcer.Last, StringComparison.Ordinal);

        // The browser that was used last tells nothing, so nothing of the others is taken for it. The one that the user names is told.
        whyNotLast = "Chrome can't be asked now";
        foreach (var text in new[] { "/www", "/www -me", "/www link" })
        {
            Assert.False(await Commands.TypedAsync(t.App, here, text));
            Assert.Equal("Chrome can't be asked now. To tell the page of another browser, name it, such as /www firefox", t.App.Announcer.Last);
        }

        Assert.Equal("[]", Variables.Fill("[$www.title$www.link$www.site$www.browser]", t.Network));
        Assert.True(await Commands.TypedAsync(t.App, here, "/www firefox title -me"));
        Assert.EndsWith("Cats", t.App.Announcer.Last, StringComparison.Ordinal);
        whyNotLast = "";
        Assert.True(await Commands.TypedAsync(t.App, here, "/pages all -me"));
        Assert.EndsWith("is reading Cats, Song - YouTube and Mail", t.App.Announcer.Last, StringComparison.Ordinal);
        Assert.True(await Commands.TypedAsync(t.App, here, "/set standin.pages_most 1"));
        Assert.Equal("Cats https://example.org/cats and 2 more", Variables.Fill("$www.links", t.Network));
        Assert.True(await Commands.TypedAsync(t.App, here, "/browsers -me"));
        Assert.EndsWith("has 3 tabs open: Firefox with 1 tab, Brave with 2 tabs", t.App.Announcer.Last, StringComparison.Ordinal);

        await Commands.TypedAsync(t.App, here, "/pages");
        Assert.Equal(["Cats, shown, Firefox window 1, https://example.org/cats?utm_source=x", "Song - YouTube, playing sound, shown, Brave window 2", "Mail, Brave window 2"], here.Lines.TakeLast(3).Select(l => l.Text));
        await Commands.TypedAsync(t.App, here, "/pages song");
        Assert.Equal("Song - YouTube, playing sound, shown, Brave window 2", here.Lines[^1].Text);

        // What is private stays so, whatever asks for it.
        pages[0] = pages[0] with { IsPrivate = true };
        await Commands.TypedAsync(t.App, here, "/pages");
        var count = here.Lines.Count;
        Assert.False(await Commands.TypedAsync(t.App, here, "/www"));
        Assert.Contains("private window", t.App.Announcer.Last, StringComparison.Ordinal);
        Assert.Equal(count + 1, here.Lines.Count);
        Assert.DoesNotContain("Cats", here.Lines[^1].Text, StringComparison.Ordinal);
        Assert.Equal("[]", Variables.Fill("[$www.title$www.link$www.site$www.browser]", t.Network));
        pages.Clear();
        await Commands.TypedAsync(t.App, here, "/pages");
        Assert.False(await Commands.TypedAsync(t.App, here, "/www"));
        Assert.Contains("No browser", t.App.Announcer.Last, StringComparison.Ordinal);
    });

    [Fact]
    public void The_site_of_what_plays_is_known_by_its_tab()
    {
        var song = new Playing("Song", "Brave") { Artist = "Ann" };
        NowPlaying.Page Tab(string title, string address = "", bool isHeard = false, bool isPrivate = false) => new(title, address, "Brave", 0, false, isHeard, isPrivate);
        Assert.Equal("YouTube", WindowsBrowsers.Choose([Tab("Mail"), Tab("Song - YouTube")], song));
        Assert.Equal("Spotify", WindowsBrowsers.Choose([Tab("Song \u2022 Ann", "https://open.spotify.com/album/1")], song));
        Assert.Equal("Netflix", WindowsBrowsers.Choose([Tab("Mail"), Tab("Netflix", isHeard: true)], song));
        Assert.Equal("", WindowsBrowsers.Choose([Tab("Song - YouTube"), Tab("Song | Vimeo")], song));
        Assert.Equal("", WindowsBrowsers.Choose([Tab("Song - YouTube", isPrivate: true)], song));
        Assert.Equal("", WindowsBrowsers.Choose([Tab("Mail")], song));
        Assert.Equal("YouTube Music", WindowsBrowsers.SiteOf(new("Song", "YouTube Music") { Browser = "Brave" }));
    }

    [Theory]
    [InlineData("Brave._crx_abc.Default", "Brave", true)]
    [InlineData("F0DC299D809B9700", "F0DC299D809B9700", false)]
    [InlineData("Spotify.exe", "", false)]
    public void The_browser_of_an_installed_site_is_known(string id, string browser, bool isSite) =>
        Assert.Equal((browser, isSite), (WindowsApps.BrowserOf(id), WindowsApps.IsInstalledSite(id)));
}
