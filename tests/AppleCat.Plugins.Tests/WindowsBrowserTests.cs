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
using Microsoft.Extensions.Time.Testing;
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
    [InlineData("localhost:3000", "https://localhost:3000")]
    [InlineData("localhost", "https://localhost")]
    [InlineData("router/", "https://router/")]
    [InlineData("my_nas:5000/admin", "https://my_nas:5000/admin")]
    [InlineData("[::1]:8080/a", "https://[::1]:8080/a")]
    [InlineData("cats:", "")]
    [InlineData("C:/Users/ann/cats.html", "")]
    public void The_address_bar_leaves_some_out(string value, string address) => Assert.Equal(address, Pages.Typed(value));

    /// <summary>A page of Chrome often has no address to tell, though the box above it does.</summary>
    [Fact]
    public void The_address_bar_is_asked_when_the_page_does_not_tell()
    {
        Assert.Equal("https://youtube.com/watch?v=abc", Pages.Either("", () => "youtube.com/watch?v=abc"));
        Assert.Equal("", Pages.Either("", () => null));
        Assert.Equal("", Pages.Either("", () => "words to search for"));
        Assert.Equal("https://example.org/one", Pages.Either("https://example.org/one", () => throw new InvalidOperationException("Not needed")));
    }

    /// <summary>A private window can be the one that plays, so it isn't left out: nothing is told then.</summary>
    [Fact]
    public void A_private_window_is_never_told_as_what_plays()
    {
        var now = DateTimeOffset.UtcNow;
        var song = new Playing("Song", "Brave") { Length = TimeSpan.FromMinutes(3) };
        var seen = new WindowsBrowsers.Seen(1, "https://example.org/one", now, "7");
        NowPlaying.Page[] tabs = [new("Song - Cats", "", "Brave", 0, false, false, false) { Handle = 1, TabId = "7" }];
        WindowsBrowsers.Seen? Decide((nint, string?)[] shown, WindowsBrowsers.Seen? before) => WindowsBrowsers.Decide(shown, before, song, [1, 2], () => tabs, now.AddMinutes(1));

        // Without a private window, each of these is told.
        Assert.Equal(seen, Decide([], seen));
        Assert.Equal(seen.Address, Decide([(1, seen.Address)], null)!.Address);
        Assert.Null(Decide([(2, null)], null));
        Assert.Null(Decide([(2, null)], seen));
        Assert.Null(Decide([(1, seen.Address), (2, null)], null));
        Assert.Null(Decide([(2, null), (1, seen.Address)], seen));
    }

    /// <summary>What a page is called goes into messages, where nothing of it may turn or color the rest.</summary>
    [Fact]
    public void Titles_of_pages_are_plain_words() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        var plugin = new BrowserExtrasPlugin { Ask = () => ([new("\u202ECats\u0003" + "04 and\r\ndogs\u2066", "https://example.org/cats", "Firefox", 0, true, false, false)], "") };
        Assert.Null(t.App.Extensions.Save("standin", "") ?? t.App.Extensions.Load("standin", isPlugin: false));
        plugin.Start(t.App.Extensions.Find("standin")!);
        Assert.Equal("Cats and dogs", Variables.Fill("$www.title", t.Network));
    });

    [Fact]
    public void A_slow_text_does_not_ask_the_browsers_again() => OneThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var t = new TestApp(clock: clock, folder: Path.Combine(_folder, "data"));
        var calls = 0;
        var plugin = WithPages(t);
        plugin.Ask = () => ([Tab(Interlocked.Increment(ref calls) == 1 ? "Cats" : "Dogs")], "");
        for (var i = 1; i <= 2; i++)
        {
            const string Text = "$www.title";
            await t.App.Extensions.PrepareAsync(Text);
            clock.Advance(TimeSpan.FromSeconds(5));
            Assert.Equal(i == 1 ? "Cats" : "Dogs", Variables.Fill(Text, t.Network));
            Assert.Equal(i, calls);
        }
    });

    [Fact]
    public void What_was_asked_for_one_text_is_too_old_for_a_later_one() => OneThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var t = new TestApp(clock: clock, folder: Path.Combine(_folder, "data"));
        var calls = 0;
        var plugin = WithPages(t);
        plugin.Ask = () => ([Tab(Interlocked.Increment(ref calls) == 1 ? "Cats" : "Dogs")], "");
        await t.App.Extensions.PrepareAsync("$www.title");
        clock.Advance(TimeSpan.FromSeconds(11));
        Assert.Equal("Cats", Variables.Fill("$www.title", t.Network));

        // Such as an answer to somebody who asks an hour later, which nothing was measured for.
        clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal("Dogs", Variables.Fill("$www.title", t.Network));
    });

    private static BrowserExtrasPlugin WithPages(TestApp t, params Page[] pages)
    {
        var plugin = new BrowserExtrasPlugin { Ask = () => (pages, "") };
        Assert.Null(t.App.Extensions.Save("standin", "") ?? t.App.Extensions.Load("standin", isPlugin: false));
        plugin.Start(t.App.Extensions.Find("standin")!);
        return plugin;
    }

    [Fact]
    public void An_ignored_browser_is_not_asked_to_read_its_tabs() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        var plugin = WithPages(t);
        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/set standin.ignored_browsers edge"));
        var asked = new List<string>();
        IReadOnlyList<Page> Read(Func<string, bool> wanted)
        {
            foreach (var program in new[] { "msedge", "firefox" }.Where(wanted))
            {
                asked.Add(program);
                if (program == "msedge")
                {
                    throw new InvalidOperationException("The browser isn't answering");
                }
            }

            return [Tab("Cats")];
        }

        plugin.Ask = () => (browser::BrowserExtras.Browsers.Read(plugin.Ignored, Read), "");
        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/www title -me"));
        Assert.Contains("Cats", t.App.Announcer.Last, StringComparison.Ordinal);
        Assert.Equal(["firefox"], asked);
    });

    private static Page Tab(string title) => new(title, $"https://example.org/{title}", "Firefox", 0, true, false, false);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_list_of_pages_keeps_the_chat_it_belongs_to(bool another) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config("#a", "#b"), folder: Path.Combine(_folder, "data")) { Server = server };
        var plugin = WithPages(t, Tab("Cats"));
        var client = new FileServersTests.Shown();
        t.App.Client = client;
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :me", ":s 366 me #a :End", ":me!u@h JOIN #b", ":s 353 me = #b :me", ":s 366 me #b :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a")?.FindPerson("me") is not null && t.Network.Find("#b")?.FindPerson("me") is not null, "the channels");
        var a = t.Conversation("#a");
        var b = t.Conversation("#b");
        t.App.Current = a;
        Assert.True(await Commands.TypedAsync(t.App, a, "/pages"));
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answered = false;
        plugin.AskAsync = async () =>
        {
            asked.TrySetResult();
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            answered = true;
            return ([Tab("Dogs")], "");
        };
        var pending = Commands.TypedAsync(t.App, b, "/pages dogs");
        string? told = null;
        bool finished;
        try
        {
            await asked.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.False(pending.IsCompleted);
            plugin.AskAsync = null;
            plugin.Ask = () => ([Tab("Rabbits")], "");
            if (another)
            {
                Assert.True(await Commands.TypedAsync(t.App, a, "/pages rabbits"));
            }
            else
            {
                client.List!.Buttons[0].Run(client.List.Rows);
                told = await server.Expect("PRIVMSG");
            }
        }
        finally
        {
            ready.SetResult();
            finished = await pending;
        }

        Assert.True(answered);
        Assert.True(finished);
        Assert.Contains(another ? "#a" : "#b", client.List!.Title, StringComparison.Ordinal);
        Assert.Equal(another ? "Rabbits" : "Dogs", ((Page)Assert.Single(client.List.Rows).Tag!).Title);
        if (another)
        {
            client.List!.Buttons[0].Run(client.List.Rows);
            told = await server.Expect("PRIVMSG");
        }

        Assert.StartsWith("PRIVMSG #a ", told, StringComparison.Ordinal);
        Assert.Contains(another ? "Rabbits" : "Cats", told, StringComparison.Ordinal);
    });

    [Fact]
    public void A_tab_keeps_its_place_when_another_one_closes() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        var plugin = WithPages(t, Tab("A"), Tab("B"), Tab("C"));
        var client = new FileServersTests.Shown();
        t.App.Client = client;
        var here = t.Network.Open("#a", ConversationKind.Channel);
        Assert.True(await Commands.TypedAsync(t.App, here, "/pages"));
        var list = client.List!;
        var selected = list.Rows[1].Key;
        plugin.Ask = () => ([Tab("B"), Tab("C"), Tab("C")], "");
        var refreshed = new TaskCompletionSource();
        list.Changed += () => refreshed.TrySetResult();
        list.Buttons.Single(b => b.Title == "_Refresh").Run([]);
        await refreshed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(selected, list.Rows[0].Key);
        Assert.Equal(3, list.Rows.Select(r => r.Key).Distinct().Count());
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Pages_tells_how_many_media_pages_were_left_out(bool onlyMedia) => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        Assert.Null(t.App.Extensions.Save("NowPlaying", "") ?? t.App.Extensions.Load("NowPlaying", isPlugin: false));
        var one = Tab("One") with { Address = "https://www.bbc.com/news/one" };
        var two = Tab("Two") with { Address = "https://www.bbc.com/news/two" };
        WithPages(t, onlyMedia ? [one, two] : [Tab("Cats"), one, two]);
        var here = t.Network.Open("#a", ConversationKind.Channel);
        t.App.Current = here;
        Assert.Equal(!onlyMedia, await Commands.TypedAsync(t.App, here, "/pages all -me"));
        Assert.Contains("2 pages of media sites left out", here.Lines[^1].Text, StringComparison.Ordinal);
        if (!onlyMedia)
        {
            Assert.Contains("Cats", here.Lines[^2].Text, StringComparison.Ordinal);
            Assert.DoesNotContain("One", here.Lines[^2].Text, StringComparison.Ordinal);
        }
    });

    [Fact]
    public void A_site_can_be_known_by_its_title_alone() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        WithPages(t, Tab("Song - YouTube") with { Address = "" });
        var here = t.Network.Open("#a", ConversationKind.Channel);
        t.App.Current = here;
        Assert.True(await Commands.TypedAsync(t.App, here, "/www site -me"));
        Assert.EndsWith("YouTube", t.App.Announcer.Last, StringComparison.Ordinal);
        Assert.False(await Commands.TypedAsync(t.App, here, "/www link -me"));
    });

    [Theory]
    [InlineData(false, "www", "tell_page", "Cats")]
    [InlineData(true, "www", "tell_page", "Cats")]
    [InlineData(false, "browsers", "tell_browsers", "Firefox")]
    [InlineData(true, "browsers", "tell_browsers", "Firefox")]
    [InlineData(false, "pages", "tell_pages", "Cats")]
    [InlineData(true, "pages", "tell_pages", "Cats")]
    public void The_browser_menu_uses_its_own_command(bool script, string command, string action, string answer) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config("#a"), folder: Path.Combine(_folder, "data")) { Server = server };
        await PluginTests.OtherCommand(t, script, command);
        WithPages(t, Tab("Cats"));
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :me", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a") is { IsIn: true }, "the channel");
        var a = t.Conversation("#a");
        t.App.Current = a;
        PluginTests.Choose(t, a, action);
        Assert.DoesNotContain("Other command", t.App.Announcer.Last, StringComparison.Ordinal);
        Assert.Contains(answer, await server.Expect("PRIVMSG #a"), StringComparison.Ordinal);
    });

    [Fact]
    public void Tells_the_page_and_lists_the_tabs() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        Assert.Equal(7, PluginTests.Install(t, typeof(BrowserExtrasPlugin), _folder).OwnSettings.Count);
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
        foreach (var text in new[] { "/www link,-me", "/www ,-ME", "/www\t-me", "/browsers ,-me" })
        {
            // Nobody is there to get it, so it would fail if it went out.
            Assert.True(await Commands.TypedAsync(t.App, here, text), text);
        }

        Assert.True(await Commands.TypedAsync(t.App, here, "/pages all,-me"));
        Assert.False(await Commands.TypedAsync(t.App, here, "/www link"));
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
        Assert.Equal("Cats, Song - YouTube and Mail", Variables.Fill("$www.pages", t.Network));

        // Who wants it tells others only of pages whose address is known.
        Assert.True(await Commands.TypedAsync(t.App, here, "/set standin.known_only on"));
        Assert.True(await Commands.TypedAsync(t.App, here, "/pages all -me"));
        Assert.EndsWith("is reading Cats, Song - YouTube and Mail", here.Lines[^2].Text, StringComparison.Ordinal);
        Assert.StartsWith("Others wouldn't get 2 tabs of these. Browsers only tell", here.Lines[^1].Text, StringComparison.Ordinal);
        Assert.Equal(here.Lines[^1].Text, t.App.Announcer.Last);
        Assert.True(await Commands.TypedAsync(t.App, here, "/set standin.pages_most 1"));
        pages.Add(pages[0] with { Title = "Dogs", Address = "https://example.org/dogs", IsShown = false });
        Assert.True(await Commands.TypedAsync(t.App, here, "/pages all -me"));
        Assert.EndsWith("is reading Cats and 3 more", here.Lines[^2].Text, StringComparison.Ordinal);

        Assert.Equal("Cats https://example.org/cats and 1 more", Variables.Fill("$www.links", t.Network));
        pages.RemoveAt(3);
        await Commands.TypedAsync(t.App, here, "/www -me");
        Assert.Equal("Cats", Variables.Fill("$www.pages", t.Network));
        var only = pages[0];
        pages.RemoveAt(0);
        Assert.False(await Commands.TypedAsync(t.App, here, "/pages all"));
        Assert.StartsWith("Nothing is told. 2 tabs left out. Browsers only tell", t.App.Announcer.Last, StringComparison.Ordinal);
        pages.Insert(0, only);
        Assert.True(await Commands.TypedAsync(t.App, here, "/browsers -me"));
        Assert.EndsWith("has 3 tabs open: Firefox with 1 tab, Brave with 2 tabs", t.App.Announcer.Last, StringComparison.Ordinal);

        await Commands.TypedAsync(t.App, here, "/pages");
        Assert.Equal(["Cats, shown, Firefox window 1, https://example.org/cats?utm_source=x", "Song - YouTube, playing sound, shown, Brave window 2", "Mail, Brave window 2"], here.Lines.TakeLast(3).Select(l => l.Text));
        await Commands.TypedAsync(t.App, here, "/pages song");
        Assert.Equal("Song - YouTube, playing sound, shown, Brave window 2", here.Lines[^1].Text);

        // Refreshing the list keeps to the words that were searched for.
        var client = new FileServersTests.Shown();
        t.App.Client = client;
        await Commands.TypedAsync(t.App, here, "/pages song");
        pages.Add(new("Song 2", "", "Brave", 1, false, false, false));
        var refreshed = new TaskCompletionSource();
        client.List!.Changed += () => refreshed.TrySetResult();
        client.List.Buttons.Single(b => b.Title == "_Refresh").Run([]);
        await refreshed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(["Song - YouTube", "Song 2"], client.List.Rows.Select(r => ((Page)r.Tag!).Title));
        t.App.Client = null;
        pages.RemoveAt(3);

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
