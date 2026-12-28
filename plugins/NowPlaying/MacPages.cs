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

using System.Text.RegularExpressions;

namespace NowPlaying;

/// <summary>
/// The tabs of the browsers that tell which of their windows are private. Only titles and addresses
/// are asked for, and none of a private window. Firefox takes no questions.
/// </summary>
internal sealed partial class MacPages(IMacPrograms programs)
{
    /// <summary>These are relatives, and take the same questions.</summary>
    private static readonly Dictionary<string, string> _names = new(StringComparer.Ordinal)
    {
        ["Google Chrome"] = "Chrome",
        ["Brave Browser"] = "Brave",
        ["Microsoft Edge"] = "Edge",
        ["Vivaldi"] = "Vivaldi",
        ["Opera"] = "Opera",
        ["Chromium"] = "Chromium",
    };

    /// <summary>These don't tell others what they have open, or not in this way. One of them can be what the user had in front, though.</summary>
    private static readonly Dictionary<string, string> _silent = new(StringComparer.Ordinal)
    {
        ["firefox"] = "Firefox",
        ["librewolf"] = "LibreWolf",
        ["zen"] = "Zen",
        ["Arc"] = "Arc",
        ["Orion"] = "Orion",
        ["DuckDuckGo"] = "DuckDuckGo",
        ["Safari Technology Preview"] = "Safari Technology Preview",
    };

    private const string Safari = "Safari";
    private const string WithoutSafari = "Safari doesn't tell which of its windows are private, so it is left out. The settings of Browser extras can include it";

    private readonly MacAsking _asking = new(programs);

    public static string NameOf(string program) => _names.GetValueOrDefault(program) ?? _silent.GetValueOrDefault(program, program);

    /// <summary>The browsers that are open, whether they can be asked or not, without those that the user wants to keep out of it.</summary>
    private List<MacProgram> Open(IReadOnlyCollection<string> ignored) =>
        [.. programs.Running([.. _names.Keys, Safari, .. _silent.Keys]).Where(b => !ignored.Contains(NameOf(b.Name), StringComparer.OrdinalIgnoreCase))];

    /// <summary>Safari doesn't tell which of its windows are private, so it is only one of them when the user wants that.</summary>
    private static List<MacProgram> Askable(List<MacProgram> open, bool takesSafari) => open.FindAll(b => _names.ContainsKey(b.Name) || (takesSafari && b.Name == Safari));

    public Task AllowAsync(bool takesSafari, IReadOnlyCollection<string> ignored) => _asking.AskAsync(Askable(Open(ignored), takesSafari));

    /// <summary>Why nothing is known of a browser that is open, or empty. With a name, only of browsers of that name.</summary>
    public string WhyNot(bool takesSafari, IReadOnlyCollection<string> ignored, string name = "")
    {
        var open = Open(ignored).FindAll(b => NameOf(b.Name).Contains(name, StringComparison.OrdinalIgnoreCase));
        return _asking.WhyNot(Askable(open, takesSafari), NameOf) is { Length: > 0 } why ? why
            : !takesSafari && open.Exists(b => b.Name == Safari) ? WithoutSafari
            : open.Find(b => _silent.ContainsKey(b.Name)) is { } silent ? Silent(silent) : "";
    }

    private static string Silent(MacProgram program) => $"{NameOf(program.Name)} doesn't tell its pages to other programs on the Mac";

    /// <summary>
    /// The tabs of every browser that may be asked, those of the window used last first. When that window is of a
    /// browser that tells nothing, there is a reason too, so that the page of another one isn't taken for it.
    /// </summary>
    public (IReadOnlyList<Page> Pages, string WhyNotLast) All(bool takesSafari, IReadOnlyCollection<string> ignored)
    {
        var open = Open(ignored);
        var inFront = programs.InFront(open);
        var pages = Of(Askable([.. inFront, .. open.Except(inFront)], takesSafari));
        return (pages, open.Count == 0 ? "" : inFront.Count == 0 && open.Count > 1 ? "It isn't known which browser you used last" : WhyNotLast(inFront.Count > 0 ? inFront[0] : open[0], pages, takesSafari, isOnly: open.Count == 1));
    }

    private string WhyNotLast(MacProgram last, List<Page> pages, bool takesSafari, bool isOnly) => _silent.ContainsKey(last.Name) ? Silent(last)
        : last.Name == Safari && !takesSafari ? WithoutSafari
        : programs.ConsentOf(last, asks: false) != MacConsent.Given ? _asking.WhyNot([last], NameOf) is { Length: > 0 } why ? why : $"{NameOf(last.Name)} can't be asked now"
        : isOnly || pages.Find(p => p.IsShown)?.Browser == NameOf(last.Name) ? "" : $"{NameOf(last.Name)} doesn't tell its page now";

    private List<Page> Of(IReadOnlyList<MacProgram> browsers)
    {
        var pages = new List<Page>();
        var window = 0;
        foreach (var program in browsers.Where(b => programs.ConsentOf(b, asks: false) == MacConsent.Given))
        {
            // Those of a browser whose tabs keep changing are left out this time. It only counts, so that it is known to be open.
            var its = Read(program, window) ?? Read(program, window) ?? [Hidden(program, window) with { IsUnsure = true }];
            pages.AddRange(its);
            window = its.Count == 0 ? window : its[^1].Window + 1;
        }

        return pages;
    }

    private static Page Hidden(MacProgram program, int window) => new("", "", NameOf(program.Name), window, IsShown: true, IsHeard: false, IsPrivate: true);

    /// <summary>
    /// The tabs of one browser. The windows are asked for by their number from the front, and that changes when
    /// one is opened, closed or brought to the front. Then a private one could be taken for another, so what
    /// was read only counts when the windows are the same afterwards. The same goes for the tabs in each. Null when
    /// something changed, or wasn't answered.
    /// </summary>
    /// <param name="window">The number of its first one here.</param>
    private List<Page>? Read(MacProgram program, int window)
    {
        var isSafari = program.Name == Safari;
        var (tab, address) = isSafari ? ("bTab", "pURL") : ("CrTb", "URL ");
        var pages = new List<Page>();
        if (All(program, "ID  ") is not { } ids || (isSafari ? ids : All(program, "mode")) is not { } windows || windows.Count != ids.Count)
        {
            return null;
        }

        for (var at = 1; at <= windows.Count; at++, window++)
        {
            if (!isSafari && windows[at - 1] is not "normal")
            {
                // Nothing more is asked about it.
                pages.Add(Hidden(program, window));
                continue;
            }

            // Titles, addresses and which tab is shown are three questions, and between them a tab can be moved, opened, closed or
            // go to another page. The title of one would then go with the address of another, so the addresses have to be the same after the rest.
            List<string>? Addresses() => Texts(programs.Ask(program, $"{address}/{tab}:all/cwin:{at}"));
            var addresses = Addresses();
            var titles = Texts(programs.Ask(program, $"pnam/{tab}:all/cwin:{at}"));
            var shown = programs.Ask(program, isSafari ? $"pidx/cTab/cwin:{at}" : $"acTI/cwin:{at}") is long number ? number : 0;
            if (addresses is null || titles?.Count != addresses.Count || (addresses.Count > 0 && (shown < 1 || shown > addresses.Count)) || Addresses()?.SequenceEqual(addresses) != true)
            {
                return null;
            }

            pages.AddRange(titles.Select((t, i) => new Page(t, addresses[i], NameOf(program.Name), window, IsShown: i + 1 == shown, IsHeard: false, IsPrivate: false)));
        }

        return (isSafari || All(program, "mode")?.SequenceEqual(windows) == true) && All(program, "ID  ")?.SequenceEqual(ids) == true ? pages : null;
    }

    /// <summary>Something of every window, or null without an answer. With one window, some answer with its value and not with a list of one.</summary>
    private List<object?>? All(MacProgram program, string what) => programs.Ask(program, what + "/cwin:all") switch { List<object?> all => all, null => null, var one => [one] };

    private static List<string>? Texts(object? answer) => answer switch
    {
        List<object?> all => [.. all.Select(t => (t as string ?? "").Trim())],
        string one => [one.Trim()],
        _ => null,
    };

    // ---- What a browser plays, for Now playing.

    private static readonly HashSet<string> _videos = new(StringComparer.Ordinal) { "YouTube", "YouTube TV", "Netflix", "Twitch", "Kick", "Vimeo", "Dailymotion", "Apple TV", "Disney+", "Hulu", "HBO Max", "Prime Video" };

    /// <summary>Pages of the browser itself, such as a new tab, which make no sound.</summary>
    private static readonly HashSet<string> _quiet = new(StringComparer.OrdinalIgnoreCase) { "about", "chrome", "chrome-search", "brave", "edge", "vivaldi", "opera" };

    private static bool IsQuiet(Page page) => _quiet.Contains(page.Address.Split(':')[0]);

    /// <summary>The address is that of one song, video or stream, and not of a page about them.</summary>
    private static bool IsPiece(string address) => Pieces().IsMatch(WebAddresses.Clean(address));

    [GeneratedRegex(@"^https?://(www\.)?(youtu\.be/[\w-]+$|music\.youtube\.com/watch\?v=|youtube\.com/(shorts|live)/[\w-]+|tv\.youtube\.com/watch/|netflix\.com/watch/\d|vimeo\.com/\d+"
        + @"|dailymotion\.com/video/|twitch\.tv/(videos/\d+|(?!(directory|downloads|drops|friends|inventory|jobs|prime|search|settings|store|subscriptions|turbo|videos|wallet)$)\w+$)|kick\.com/[\w-]+/videos/\w"
        + @"|hulu\.com/watch/|disneyplus\.com/([\w-]+/)?(play|video)/|(play\.)?(hbo)?max\.com/(video/)?watch/|crunchyroll\.com/([\w-]+/)?watch/|nebula\.tv/videos/|rumble\.com/v[\w-]+\.html"
        + @"|odysee\.com/@[^/]+/[^/]+|bilibili\.com/video/|nicovideo\.jp/watch/|ted\.com/talks/\w|tiktok\.com/@[^/]+/video/\d|[\w-]+\.bandcamp\.com/track/)")]
    private static partial Regex Pieces();

    /// <summary>The browsers that make a sound now.</summary>
    private IReadOnlyList<MacProgram> HeardNow => programs.Heard(programs.Running(_names.Keys));

    public Task AllowHeardAsync() => _asking.AskAsync(HeardNow);

    public string WhyNotHeard()
    {
        var heard = HeardNow;
        return heard.Count == 0 ? "" : _asking.WhyNot(heard, NameOf) is { Length: > 0 } why ? why
            : $"{string.Join(" and ", heard.Select(b => NameOf(b.Name)))} plays something, but not what. It is only known for sure when a browser has no other page open";
    }

    /// <summary>A site that was installed as an app of its own runs in this. Its sound is that of its browser, which doesn't count it among its tabs.</summary>
    private static readonly string[] _apps = ["app_mode_loader"];

    /// <summary>
    /// What the browsers play. They only tell that they make a sound, and not which tab does. Any page can,
    /// also one of news beside a video that was paused. So it is only known when there is no other page.
    /// </summary>
    public IReadOnlyList<Playing> Playing() => programs.Running(_apps).Count > 0 ? [] : [.. HeardNow.GroupBy(b => b.Name).Select(g => Choose(Of([.. g]))).OfType<Playing>()];

    internal static Playing? Choose(IReadOnlyList<Page> pages)
    {
        if (pages.Any(p => p.IsPrivate) || pages.Where(p => !IsQuiet(p)).Take(2).ToList() is not [{ Title.Length: > 0 } page] || !IsPiece(page.Address))
        {
            return null;
        }

        var site = WebSites.OfAddress(page.Address);
        return new(Bare(page.Title, site), page.Browser) { Site = site, Address = WebAddresses.Clean(page.Address), Type = _videos.Contains(site) ? "video" : "" };
    }

    /// <summary>A title without the number of messages before it and the site after it.</summary>
    private static string Bare(string title, string site)
    {
        title = Messages().Replace(title, "");
        var end = title.Length - site.Length;
        return end > 3 && title.EndsWith(site, StringComparison.OrdinalIgnoreCase) && title[end - 1] == ' ' && title[end - 2] is '-' or '|' or '\u2013' or '\u2014' or '\u2022' or '\u00B7'
            ? title[..(end - 2)].Trim() : title;
    }

    [GeneratedRegex(@"^\(\d+\+?\)\s+")]
    private static partial Regex Messages();
}
