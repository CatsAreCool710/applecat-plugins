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

using System.Collections.Immutable;
using System.Text.RegularExpressions;
using AppleCat.Core;
using AppleCat.Core.Extensions;
using NowPlaying;

namespace BrowserExtras;

/// <summary>
/// Tells others the page that is open in a browser, and lists the tabs of every browser. Everything
/// comes from the browsers on this computer. What is in a private window is told to nobody.
/// </summary>
public sealed class BrowserExtrasPlugin : IPlugin
{
    /// <summary>How long a variable waits for the browsers.</summary>
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(1);

    /// <summary>How long a command does, while everything else goes on.</summary>
    private static readonly TimeSpan _longPatience = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan _fresh = TimeSpan.FromSeconds(1);

    /// <summary>For a text that is filled in now, whose other variables have ten seconds at most.</summary>
    private static readonly TimeSpan _forText = TimeSpan.FromSeconds(12);

    private static readonly ImmutableArray<(string Name, string Value)> _presets =
    [
        ("Title, link and browser", "/me is reading $title[ $link][ in $browser]"),
        ("Title and link", "/me is reading $title[ $link]"),
        ("Only the title and link", "$title[ $link]"),
        ("Only the title", "/me is reading $title"),
        ("Only the link", "$link"),
        ("Site and title", "/me is on $site: $title"),
        ("Title, link, browser and tabs", "/me is reading $title[ $link] in $browser, with $tabs open"),
        ("Everything", "/me is reading $title[ on $site][ $link][ in $browser][, with $tabs open][, $browserswithtabs]"),
    ];

    private static readonly ImmutableArray<(string Name, string Value)> _browserPresets =
    [
        ("Browsers with their tabs", "/me has $tabs open: $browserswithtabs"),
        ("How many tabs", "/me has $tabs open"),
        ("Only the browsers", "/me is using $browsers"),
        ("Everything", "/me has $tabs open: $browserswithtabs[, on $sites][, reading $links]"),
    ];

    private static readonly ImmutableArray<(string Name, string Value)> _pagesPresets =
    [
        ("Titles", "/me is reading $pages"),
        ("Titles and links", "/me is reading $links"),
        ("Sites", "/me is on $sites"),
        ("Titles and browsers", "/me is reading $pages in $browsers"),
        ("Everything", "/me is reading $links[, on $sites][, with $tabs open][, $browserswithtabs]"),
    ];

    /// <summary>What /www can tell by itself.</summary>
    private static readonly Dictionary<string, string> _parts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["title"] = "$title",
        ["link"] = "$link",
        ["site"] = "$site",
        ["browser"] = "$browser",
        ["tabs"] = "$tabs",
    };

    private readonly Lock _asking = new();
    private ListContent? _list;
    private long _request;
    private Extension _applecat = null!;
    private Func<string> _format = static () => "";
    private Func<string> _browsersFormat = static () => "";
    private Func<string> _pagesFormat = static () => "";
    private Func<string> _most = static () => "10";
    private Func<string> _skipsMedia = static () => "on";
    private Func<string> _knownOnly = static () => "off";
    private Func<string> _ignored = static () => "";
    private bool _isLate;
    private bool _isOver;
    private IReadOnlyList<Page> _last = [];

    /// <summary>Why the page that the user had in front last isn't one of those, or empty.</summary>
    private string _whyNotLast = "";
    private long _askedAt;
    private bool _prepared;
    private TimeProvider _clock = TimeProvider.System;
    private Conversation? _where;

    /// <summary>What the pages in the list were searched for, which stays so when it is refreshed.</summary>
    private string _words = "";

    /// <summary>For tests, which have no browser.</summary>
    internal Func<(IReadOnlyList<Page> Pages, string WhyNotLast)> Ask { get; set; }

    /// <summary>For tests that hold back a reply without taking up a worker.</summary>
    internal Func<Task<(IReadOnlyList<Page> Pages, string WhyNotLast)>>? AskAsync { get; set; }

    /// <summary>Only on a Mac, which has it.</summary>
    private Func<string> _safari = static () => "off";

    private bool TakesSafari => _safari() == "on";

    internal string[] Ignored => _ignored().Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    public BrowserExtrasPlugin()
    {
        Ask = () => Browsers.All(TakesSafari, Ignored);
    }

    private ListContent ListFor(Conversation? where)
    {
        static Page PageOf(ListEntry row) => (Page)row.Tag!;
        static bool HasLink(ListEntry row) => PageOf(row).Address.Length > 0;
        return new ListContent(where is { IsTalk: true } ? $"Open pages for {where.Title} on {where.Network.Title}" : "Open pages")
        {
            About = Browsers.About,
            Empty = "No browser has a page open",
            HasFilter = true,
            Buttons =
            [
                new("_Tell this channel or chat", rows => Tell(where, PageOf(rows[0]))) { IsFor = r => !PageOf(r).IsPrivate, Closes = true },
                new("_Copy link", rows => _applecat.Copy(SafeLinks.Clean(PageOf(rows[0]).Address).Address ?? PageOf(rows[0]).Address)) { IsFor = HasLink },
                new("Copy t_itle", rows => _applecat.Copy(PageOf(rows[0]).Title)),
                new("_Refresh", rows => { _ = ShowAsync(where, _words, refresh: true); }) { NeedsRow = false },
            ],
        };
    }

    public void Start(Extension applecat)
    {
        ArgumentNullException.ThrowIfNull(applecat);
        _applecat = applecat;
        applecat.Title = "Browser extras";
        _clock = applecat.App.Clock;
        applecat.Help = HelpText.All;
        applecat.VariableSpace = "www";
        applecat.OnUnload(() => _isOver = true);
        _format = applecat.AddSetting(new ExtensionSetting("format", "What /www says", _presets[0].Value)
        {
            HasVariables = true,
            Presets = _presets,
            WhyNot = static text => string.IsNullOrWhiteSpace(text) ? "type something, such as $title $link" : null,
        });
        _browsersFormat = applecat.AddSetting(new ExtensionSetting("browsers_format", "What /browsers says", _browserPresets[0].Value)
        {
            HasVariables = true,
            Presets = _browserPresets,
            WhyNot = static text => string.IsNullOrWhiteSpace(text) ? "type something, such as $browserswithtabs" : null,
        });
        _pagesFormat = applecat.AddSetting(new ExtensionSetting("pages_format", "What /pages all says", _pagesPresets[0].Value)
        {
            HasVariables = true,
            Presets = _pagesPresets,
            WhyNot = static text => string.IsNullOrWhiteSpace(text) ? "type something, such as $pages" : null,
        });
        _most = applecat.AddSetting(new ExtensionSetting("pages_most", "Most pages that /pages all names", "10") { Kind = ExtensionSettingKind.Number, Least = 1, Most = 50 });
        _skipsMedia = applecat.AddSetting(new ExtensionSetting("skip_media", "Leave YouTube and the like out of /pages all when Now playing is installed", "on") { Kind = ExtensionSettingKind.Switch });
        if (!Browsers.TellEveryAddress)
        {
            _knownOnly = applecat.AddSetting(new ExtensionSetting("known_only", "Leave tabs whose address isn't known out of /pages all", "off") { Kind = ExtensionSettingKind.Switch });
        }

        _ignored = applecat.AddSetting(new ExtensionSetting("ignored_browsers", "Browsers to ignore, such as Edge, Brave"));

        if (Browsers.Safari is { } safari)
        {
            _safari = applecat.AddSetting(safari);
        }

        void Add(string name, string about, Func<Page, string> read) => applecat.AddVariable(name, about, () => (_told.Value ?? Shown(Pages(), "")) is { } page && WhyNotAt(page) is null ? read(page) : "");
        Add("title", "the title of the page in the browser window that you used last", p => p.Title);
        Add("link", "its address, without what sites add to follow you", p => SafeLinks.Clean(p.Address).Address ?? "");
        Add("site", "the name of its site, such as YouTube, when it is a known one, or else its address, such as example.org", SiteOf);
        Add("browser", "the browser that it is in, such as Brave", p => p.Browser);
        applecat.AddVariable("tabs", "how many tabs are open in your browsers, such as 12 tabs. Those of private windows aren't counted", () => Tabs(Pages().Count(p => !p.IsPrivate)));
        applecat.AddVariable("browsers", "every browser that is open, such as Brave and Edge", () => string.Join(" and ", ByBrowser().Select(b => b.Key)));
        applecat.AddVariable("browserswithtabs", "every browser that is open with how many tabs it has, such as Brave with 12 tabs", () => string.Join(", ", ByBrowser().Select(b => $"{b.Key} with {Tabs(b.Count())}")));

        applecat.AddVariable("pages", "the titles of your open pages, such as Cats, Dogs and 3 more", () => Some(p => p.Title));
        applecat.AddVariable("links", "the same, with the link of each that has one", () => Some(p => SafeLinks.Clean(p.Address).Address is { } link ? $"{p.Title} {link}" : p.Title));
        applecat.AddVariable("sites", "the sites of your open pages, as far as they are known", () => Some(SiteOf));

        // Keys, aliases and messages with some of them don't keep everything else waiting.
        applecat.OnVariablesWanted(_ => RefreshAsync(preparing: true));
        applecat.AddCommand("www", "[BROWSER] [title, link, site, browser or tabs] [-me]", "Tells this channel or chat which page is open in the browser window that you used last, or in one browser, or only a part of that. With -me, only you get it",
            WwwAsync, (_, words) => [.. _parts.Keys, .. _last.Where(p => !p.IsPrivate).Select(p => p.Browser).Distinct(), "-me"]);
        applecat.AddCommand("browsers", "[-me]", "Tells this channel or chat which browsers are open, with how many tabs. With -me, only you get it", BrowsersAsync, static (_, words) => words.Count == 1 ? ["-me"] : null);
        applecat.AddCommand("pages", "[WORDS] or all [-me]", "Lists the tabs that are open in your browsers, or only those with some words in their title, to tell others about one or copy its link. Only you see the list. all tells this channel or chat what is open, and with -me only you", List,
            static (_, words) => words.Count == 1 ? ["all"] : words[1].Equals("all", StringComparison.OrdinalIgnoreCase) ? ["-me"] : null);
        applecat.AddAction(new ExtensionAction("tell_page", "Tell the open page", t => _ = WwwAsync(new CommandCall(applecat.App, t.Conversation!, ""))) { Place = ActionPlace.Extras, Group = "Browser", IsFor = t => t.Conversation?.IsTalk == true });
        applecat.AddAction(new ExtensionAction("tell_browsers", "Tell the open browsers", t => _ = BrowsersAsync(new CommandCall(applecat.App, t.Conversation!, ""))) { Place = ActionPlace.Extras, Group = "Browser", IsFor = t => t.Conversation?.IsTalk == true });
        applecat.AddAction(new ExtensionAction("tell_pages", "Tell all open pages", t => _ = List(new CommandCall(applecat.App, t.Conversation!, "all"))) { Place = ActionPlace.Extras, Group = "Browser", IsFor = t => t.Conversation?.IsTalk == true });
        applecat.AddAction(new ExtensionAction("open_pages", "Open pages\u2026", t => _ = ShowAsync(t.Conversation, "")) { Place = ActionPlace.Extras, Group = "Browser" });
    }

    /// <summary>The page that is being told, when it isn't the one that is open.</summary>
    private readonly AsyncLocal<Page?> _told = new();

    /// <summary>Only the user gets what is told.</summary>
    private readonly AsyncLocal<bool> _isOnlyForUser = new();

    private const string Late = "A browser takes too long to answer. Try again in a moment";

    /// <summary>
    /// What follows a command, without -me, and whether that was there. This decides who gets the answer,
    /// since AppleCat itself doesn't know that these commands take commas too.
    /// </summary>
    private static (List<string> Words, bool IsOnlyMe) Read(string rest)
    {
        var all = rest.Split([' ', '\t', '\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries).ToList();
        return (all.FindAll(w => !w.Equals("-me", StringComparison.OrdinalIgnoreCase)), all.Exists(w => w.Equals("-me", StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Tells what a format says. Once the plugin is unloaded, its variables would only be their names.</summary>
    private async Task<bool> SayAsync(CommandCall c, string format, bool isOnlyMe) => !_isOver && await _applecat.TellAsync(c.Conversation, format, isOnlyMe);

    private async Task<bool> WwwAsync(CommandCall c)
    {
        var (words, isOnlyMe) = Read(c.Rest);
        var parts = words.Where(_parts.ContainsKey).Select(w => _parts[w]).ToList();
        var browser = string.Join(' ', words.Where(w => !_parts.ContainsKey(w)));
        var pages = await RefreshAsync();
        if (browser.Length > 0 && !pages.Any(p => IsIn(p, browser)))
        {
            return Answer(c, _isLate ? Late : await NothingAsync(pages.Count == 0 ? "No browser has a page open" : $"{browser} isn't open. Open are {string.Join(", ", pages.Select(p => p.Browser).Distinct())}", browser));
        }

        if (browser.Length == 0 && !_isLate && _whyNotLast.Length > 0)
        {
            // The page of another browser isn't what the user had in front, so nothing is told of it unless they name it.
            var other = pages.FirstOrDefault(p => p.IsShown && !p.IsPrivate)?.Browser;
            return Answer(c, _whyNotLast + (other is null ? "" : $". To tell the page of another browser, name it, such as /www {other.ToLowerInvariant()}"));
        }

        var page = Shown(pages, browser);
        var format = parts.Count > 0 ? string.Join(' ', parts) : _format();
        if (WhyNot(page, format) is { } reason)
        {
            return Answer(c, page is not null ? reason : _isLate ? Late : await NothingAsync(reason));
        }

        return await TellAsync(page!, () => SayAsync(c, format, isOnlyMe));
    }

    private async Task<bool> BrowsersAsync(CommandCall c)
    {
        var (words, isOnlyMe) = Read(c.Rest);
        if (words.Count > 0)
        {
            return Answer(c, "/browsers [-me]");
        }

        return (await RefreshAsync()).Any(p => !p.IsPrivate) ? await SayAsync(c, _browsersFormat(), isOnlyMe) : Answer(c, _isLate ? Late : await NothingAsync("No browser is open"));
    }

    private static string SiteOf(Page page) => WebSites.OfAddress(page.Address) is { Length: > 0 } site ? site : WebSites.OfTitle(page.Title) is { Length: > 0 } its ? its
        : SafeLinks.Clean(page.Address).Address is { } address ? new Uri(address).Host is var host && host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host : "";

    /// <summary>
    /// The pages that /pages all tells of. Browsers keep the addresses of tabs in the background to
    /// themselves, and such a page can be on the user's own network, so who wants it tells only the others.
    /// </summary>
    private IEnumerable<Page> Told() => Tellable().Where(p => p.Address.Length > 0 || _isOnlyForUser.Value || _knownOnly() != "on");

    private static bool IsMedia(Page page) => WebSites.OfAddress(page.Address).Length > 0 || WebSites.OfTitle(page.Title).Length > 0;

    private bool SkipsMedia => _skipsMedia() == "on" && _applecat.App.Extensions.Find("NowPlaying") is not null;

    private IEnumerable<Page> Named() => Pages().Where(p => p.Title.Length > 0 && WhyNotAt(p) is null);

    /// <summary>Now playing has a command of its own for what plays.</summary>
    private IEnumerable<Page> Tellable() => SkipsMedia ? Named().Where(p => !IsMedia(p)) : Named();

    private string Some(Func<Page, string> read)
    {
        // The ones that windows show are what the user is at.
        var all = Told().OrderByDescending(p => p.IsShown).Select(read).Where(t => t.Length > 0).Distinct().ToList();
        var most = int.Parse(_most(), System.Globalization.CultureInfo.InvariantCulture);
        return all.Count > most ? $"{string.Join(", ", all.Take(most))} and {all.Count - most} more"
            : all.Count > 1 ? $"{string.Join(", ", all.SkipLast(1))} and {all[^1]}" : string.Concat(all);
    }

    private static bool IsIn(Page page, string browser) => page.Browser.Contains(browser, StringComparison.OrdinalIgnoreCase);

    private static string Tabs(int count) => count == 1 ? "1 tab" : count.ToString(System.Globalization.CultureInfo.CurrentCulture) + " tabs";

    private IEnumerable<IGrouping<string, Page>> ByBrowser() => Pages().Where(p => !p.IsPrivate).GroupBy(p => p.Browser);

    /// <summary>Why nothing about a page can be told to others, or null. One without an address still has a title.</summary>
    private static string? WhyNotAt(Page page) => page.IsUnsure ? $"The tabs of {page.Browser} changed while it was asked, so nothing is told. Try again"
        : page.IsPrivate ? "That page is in a private window, so it isn't told"
        : page.Address.Length > 0 && SafeLinks.Clean(page.Address) is { Address: null, WhyNot: var why } ? "The page isn't told. " + why : null;

    /// <summary>Why a page can't be told to others, or null.</summary>
    internal string? WhyNot(Page? page, string? format = null) => page is null ? "No browser has a page open"
        : WhyNotAt(page) ?? (page.Address.Length == 0 && Regex.Matches(format ?? _format(), @"\$\{?(?:www\.)?(\w+)").All(n =>
            n.Groups[1].ValueSpan is "link" || (n.Groups[1].ValueSpan is "site" && SiteOf(page).Length == 0)) ? "The page isn't told. " + SafeLinks.Clean("").WhyNot : null);

    private async Task<bool> TellAsync(Page page, Func<Task<bool>> tell)
    {
        _told.Value = page;
        try
        {
            return await tell();
        }
        finally
        {
            _told.Value = null;
        }
    }

    private void Tell(Conversation? to, Page page)
    {
        if (to is not { IsTalk: true } where)
        {
            _applecat.App.Announcer.Answer("Open a channel or private chat first");
        }
        else if (WhyNot(page) is { } reason)
        {
            _applecat.App.Announcer.Answer(reason);
        }
        else
        {
            _ = TellAsync(page, () => _applecat.TellAsync(where, _format()));
        }
    }

    /// <summary>Why nothing is known of the browsers, where the system tells.</summary>
    private async Task<string> NothingAsync(string text, string browser = "") => await Task.Run(() => Browsers.WhyNot(TakesSafari, Ignored, browser)) is { Length: > 0 } why ? why : text;

    private static bool Answer(CommandCall c, string text)
    {
        c.App.Announcer.Answer(text);
        return false;
    }

    private async Task<bool> List(CommandCall c)
    {
        if (Read(c.Rest) is ([var word], var isOnlyMe) && word.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            await RefreshAsync();
            return await TellAllAsync(c, isOnlyMe);
        }

        await ShowAsync(c.Conversation, c.Rest);
        return true;
    }

    private async Task<bool> TellAllAsync(CommandCall c, bool isOnlyForUser)
    {
        var hidden = _knownOnly() == "on" ? Tellable().Count(p => p.Address.Length == 0) : 0;
        const string Why = "Browsers only tell the address of the tab that each window shows, and the others could be on your own network";
        var media = SkipsMedia ? Named().Count(IsMedia) : 0;
        var leftOut = media == 1 ? "1 page of a media site left out" : $"{media} pages of media sites left out";
        var text = hidden > 0 ? $"{(isOnlyForUser ? $"Others wouldn't get {Tabs(hidden)} of these" : $"{Tabs(hidden)} left out")}. {Why}" : "";
        if (media > 0)
        {
            text = hidden > 0 ? $"{text}. {leftOut}" : leftOut;
        }

        _isOnlyForUser.Value = isOnlyForUser;
        try
        {
            if (!Told().Any())
            {
                return Answer(c, _isLate ? Late : text.Length > 0 ? $"Nothing is told. {text}. /pages lists them, to tell about one" : await NothingAsync("No page is open that can be told"));
            }

            var isDone = await SayAsync(c, _pagesFormat(), isOnlyForUser);
            if (isDone && text.Length > 0)
            {
                // After what is told, and without cutting it off.
                c.Show(text);
                c.App.Announcer.Hint(text);
            }

            return isDone;
        }
        finally
        {
            _isOnlyForUser.Value = false;
        }
    }

    private async Task ShowAsync(Conversation? where, string words, bool refresh = false)
    {
        if (_isOver || (refresh && where != _where))
        {
            return;
        }

        var request = ++_request;
        var pages = await RefreshAsync(request);
        if (_isOver || request != _request)
        {
            return;
        }

        var why = refresh ? "" : _isLate ? Late : pages.Count == 0 ? await NothingAsync("") : "";
        if (_isOver || request != _request)
        {
            return;
        }

        if (_list is null || _where != where)
        {
            _list?.Close();
            _list = ListFor(where);
        }

        (_where, _words) = (where, words);
        _list.Set(Rows(pages, words));
        if (!refresh)
        {
            if (why.Length > 0)
            {
                _applecat.App.Announcer.Answer(why);
            }

            _applecat.Show(_list);
        }
    }

    private static IEnumerable<ListEntry> Rows(IReadOnlyList<Page> pages, string words)
    {
        var all = words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var hasWindows = pages.Select(p => p.Window).Distinct().Count() > 1;
        var seen = new Dictionary<string, int>();
        foreach (var p in pages)
        {
            var text = Row(p, hasWindows);
            if (Array.TrueForAll(all, w => text.Contains(w, StringComparison.CurrentCultureIgnoreCase)))
            {
                var window = p.Handle != 0 ? p.Handle : p.Window;
                var key = $"{window}/{p.Title.Length}/{p.Title}/{p.Address.Length}/{p.Address}";
                var previous = seen.GetValueOrDefault(key);
                seen[key] = previous + 1;
                yield return new ListEntry(previous == 0 ? key : $"{key}/{previous}", text) { Tag = p };
            }
        }
    }

    /// <summary>A tab as it is read: its title first, since that is what tells them apart.</summary>
    internal static string Row(Page page, bool hasWindows) =>
        (page.Title.Length > 0 ? page.Title : "Untitled") + (page.IsHeard ? ", playing sound" : "") + (page.IsShown ? ", shown" : "") + (page.IsUnsure ? ", changing" : page.IsPrivate ? ", private" : "")
        + $", {page.Browser}{(hasWindows ? $" window {page.Window + 1}" : "")}" + (page.Address.Length > 0 ? $", {page.Address}" : "");

    /// <summary>The page in the window that was used last, of any browser or of one. None when it is known that this window is of a browser that doesn't tell.</summary>
    private Page? Shown(IReadOnlyList<Page> pages, string browser) => browser.Length == 0 && _whyNotLast.Length > 0 ? null : pages.FirstOrDefault(p => p.IsShown && IsIn(p, browser));

    /// <summary>Asks the browsers anew, and lets everything else go on meanwhile.</summary>
    private async Task<IReadOnlyList<Page>> RefreshAsync(long? request = null, bool preparing = false)
    {
        await Browsers.AllowAsync(TakesSafari, Ignored);
        var asking = AskAsync?.Invoke() ?? Task.Run(Ask);
        (IReadOnlyList<Page> Pages, string WhyNotLast) open;
        var late = false;
        try
        {
            open = await asking.WaitAsync(_longPatience);
        }
        catch (TimeoutException)
        {
            open = ([], "");
            late = true;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // The browser was closed just now.
            open = ([], "");
        }

        if (!_isOver && (request is null || request == _request))
        {
            Keep(open, late, preparing);
        }

        return _last;
    }

    private void Keep((IReadOnlyList<Page> Pages, string WhyNotLast) open, bool isLate, bool preparing = false)
    {
        lock (_asking)
        {
            var ignored = Ignored;
            _prepared = preparing;
            _whyNotLast = open.WhyNotLast;
            _last = [.. open.Pages.Where(p => !ignored.Contains(p.Browser, StringComparer.OrdinalIgnoreCase))
                .Select(p => p with { Title = Phrases.Plain(p.Title) })];
            (_isLate, _askedAt) = (isLate, _clock.GetTimestamp());
        }
    }

    /// <summary>What the browsers told a moment ago, or tell now.</summary>
    private IReadOnlyList<Page> Pages()
    {
        lock (_asking)
        {
            if (_askedAt == 0 || _clock.GetElapsedTime(_askedAt) >= (_prepared ? _forText : _fresh))
            {
                // Not on the window's own thread, where waiting for a browser could wait for itself.
                var asking = Task.Run(Ask);
                try
                {
                    var isDone = asking.Wait(_patience);
                    Keep(isDone ? asking.Result : ([], ""), isLate: !isDone);
                }
                catch (AggregateException)
                {
                    // The browser was closed just now.
                    Keep(([], ""), isLate: false);
                }
            }

            return _last;
        }
    }
}
