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
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _fresh = TimeSpan.FromSeconds(1);

    private static readonly ImmutableArray<(string Name, string Value)> _presets =
    [
        ("Title and link", "/me is reading $pagetitle[ $pageurl]"),
        ("Only the title and link", "$pagetitle[ $pageurl]"),
        ("Only the link", "$pageurl"),
        ("Title, link and browser", "/me is reading $pagetitle[ $pageurl][ in $browser]"),
    ];

    private readonly Lock _asking = new();
    private readonly ListContent _list;
    private Extension _applecat = null!;
    private Func<string> _format = static () => "";
    private Func<string> _ignored = static () => "";
    private IReadOnlyList<Page> _last = [];
    private long _askedAt;
    private Conversation? _where;

    /// <summary>For tests, which have no browser.</summary>
    internal Func<IReadOnlyList<Page>> Ask { get; set; } = static () => WindowsPages.All(WindowsNames.Of);

    public BrowserExtrasPlugin()
    {
        static Page PageOf(ListEntry row) => (Page)row.Tag!;
        static bool HasLink(ListEntry row) => PageOf(row).Address.Length > 0;
        _list = new ListContent("Open pages")
        {
            About = "The tabs of your browsers. Browsers only tell the address of the tab that each window shows.",
            Empty = "No browser has a page open",
            HasFilter = true,
            Buttons =
            [
                new("_Tell this conversation", rows => Tell(PageOf(rows[0]))) { IsFor = r => !PageOf(r).IsPrivate, Closes = true },
                new("_Copy link", rows => _applecat.Copy(PageAddresses.Clean(PageOf(rows[0]).Address).Address ?? PageOf(rows[0]).Address)) { IsFor = HasLink },
                new("Copy t_itle", rows => _applecat.Copy(PageOf(rows[0]).Title)),
                new("_Refresh", _ => Fill(isFresh: true)) { NeedsRow = false },
            ],
        };
    }

    public void Start(Extension applecat)
    {
        ArgumentNullException.ThrowIfNull(applecat);
        _applecat = applecat;
        applecat.Title = "Browser extras";
        _format = applecat.AddSetting(new ExtensionSetting("format", "What /www says", _presets[0].Value)
        {
            HasVariables = true,
            Presets = _presets,
            WhyNot = static text => string.IsNullOrWhiteSpace(text) ? "type something, such as $pagetitle $pageurl" : null,
        });
        _ignored = applecat.AddSetting(new ExtensionSetting("ignored_browsers", "Browsers to ignore, such as Edge, Brave"));

        void Add(string name, string about, Func<Page, string> read) => applecat.AddVariable(name, about, () => (_told.Value ?? Shown()) is { IsPrivate: false } page ? read(page) : "");
        Add("pagetitle", "the title of the page in the browser window that you used last", p => p.Title);
        Add("pageurl", "its address, without what sites add to follow you", p => PageAddresses.Clean(p.Address).Address ?? "");
        Add("pagesite", "the name of its site, such as YouTube, when it is a known one, or else its address, such as example.org", p => WebSites.OfAddress(p.Address) is { Length: > 0 } site ? site
            : PageAddresses.Clean(p.Address).Address is { } address ? new Uri(address).Host is var host && host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host : "");
        Add("browser", "the browser that it is in, such as Firefox", p => p.Browser);
        applecat.AddVariable("pagecount", "how many tabs are open in your browsers", () => Pages().Count.ToString(System.Globalization.CultureInfo.CurrentCulture));

        applecat.AddCommand("www", "[-me]", "Tells this conversation which page is open in the browser window that you used last. With -me, only you hear it", c => WwwAsync(c), static (_, words) => words.Count == 1 ? ["-me"] : null);
        applecat.AddCommand("pages", "[WORDS]", "Lists the tabs that are open in your browsers, or only those with some words in their title, to tell others about one or copy its link. Only you see it", List);
        applecat.AddAction(new ExtensionAction("tell_page", "Tell the open page", t => _ = Commands.DoAsync(applecat.App, t.Conversation!, "/www")) { Place = ActionPlace.Extras, Group = "Browser", IsFor = t => t.Conversation?.IsTalk == true });
        applecat.AddAction(new ExtensionAction("open_pages", "Open pages\u2026", t => Show(t.Conversation, "")) { Place = ActionPlace.Extras, Group = "Browser" });
    }

    /// <summary>The page that is being told, when it isn't the one that is open.</summary>
    private readonly AsyncLocal<Page?> _told = new();

    private async Task<bool> WwwAsync(CommandCall c)
    {
        if (c.Rest.Length > 0 && !c.Rest.Equals("-me", StringComparison.OrdinalIgnoreCase))
        {
            return Answer(c, "/www [-me]");
        }

        var page = Shown();
        if (WhyNot(page) is { } reason)
        {
            return Answer(c, reason);
        }

        return await TellAsync(page!, () => c.TellAsync(_format()));
    }

    /// <summary>Why a page can't be told to others, or null.</summary>
    internal string? WhyNot(Page? page)
    {
        if (page is null)
        {
            return "No browser has a page open";
        }

        if (page.IsPrivate)
        {
            return "That page is in a private window, so it isn't told";
        }

        // One without an address still has a title, if that is what the user wants to tell.
        return PageAddresses.Clean(page.Address) is { Address: null, WhyNot: var why } && (page.Address.Length > 0 || !_format().Contains("$pagetitle", StringComparison.OrdinalIgnoreCase)) ? "The page isn't told. " + why : null;
    }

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

    private void Tell(Page page)
    {
        if (_where is not { IsTalk: true } where)
        {
            _applecat.App.Announcer.Answer("Open a channel or private chat first");
        }
        else if (WhyNot(page) is { } reason)
        {
            _applecat.App.Announcer.Answer(reason);
        }
        else
        {
            _ = TellAsync(page, () => _applecat.App.TellAsync(where, _format()));
        }
    }

    private static bool Answer(CommandCall c, string text)
    {
        c.App.Announcer.Answer(text);
        return false;
    }

    private Task<bool> List(CommandCall c)
    {
        Show(c.Conversation, c.Rest);
        return Task.FromResult(true);
    }

    private void Show(Conversation? where, string words)
    {
        _where = where;
        Fill(isFresh: true, words);
        _applecat.Show(_list);
    }

    private void Fill(bool isFresh, string words = "")
    {
        var all = words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var windows = Pages(isFresh).Select(p => p.Window).Distinct().Count();
        _list.Set(Pages().Select((p, i) => new ListEntry($"{p.Window}/{p.Title}/{i}", Row(p, windows > 1)) { Tag = p })
            .Where(r => Array.TrueForAll(all, w => r.Text.Contains(w, StringComparison.CurrentCultureIgnoreCase))));
    }

    /// <summary>A tab as it is read: its title first, since that is what tells them apart.</summary>
    internal static string Row(Page page, bool hasWindows) =>
        (page.Title.Length > 0 ? page.Title : "Untitled") + (page.IsHeard ? ", playing sound" : "") + (page.IsShown ? ", shown" : "") + (page.IsPrivate ? ", private" : "")
        + $", {page.Browser}{(hasWindows ? $" window {page.Window + 1}" : "")}" + (page.Address.Length > 0 ? $", {page.Address}" : "");

    /// <summary>The page in the window that was used last.</summary>
    private Page? Shown() => Pages().FirstOrDefault(p => p.IsShown);

    private IReadOnlyList<Page> Pages(bool isFresh = false)
    {
        lock (_asking)
        {
            if (!isFresh && _askedAt != 0 && TimeProvider.System.GetElapsedTime(_askedAt) < _fresh)
            {
                return _last;
            }

            // Not on the window's own thread, where waiting for a browser could wait for itself.
            var asking = Task.Run(Ask);
            try
            {
                var ignored = _ignored().Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                _last = asking.Wait(_patience) ? [.. asking.Result.Where(p => !ignored.Contains(p.Browser, StringComparer.OrdinalIgnoreCase))] : [];
            }
            catch (AggregateException)
            {
                // The browser was closed just now.
                _last = [];
            }

            _askedAt = TimeProvider.System.GetTimestamp();
            return _last;
        }
    }
}
