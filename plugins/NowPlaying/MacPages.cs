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

    private const string Safari = "Safari";

    private readonly MacAsking _asking = new(programs);

    public static string NameOf(string program) => _names.GetValueOrDefault(program, program);

    /// <summary>Safari doesn't tell which of its windows are private, so it is only one of them when the user wants that.</summary>
    private IReadOnlyList<MacProgram> Open(bool takesSafari) => programs.Running(takesSafari ? [.. _names.Keys, Safari] : _names.Keys);

    public bool IsSafariOpen => programs.Running([Safari]).Count > 0;

    public Task AllowAsync(bool takesSafari) => _asking.AskAsync(Open(takesSafari));

    public string WhyNot(bool takesSafari) => _asking.WhyNot(Open(takesSafari), NameOf);

    /// <summary>The tabs of every browser that may be asked, those of the window used last first.</summary>
    public IReadOnlyList<Page> All(bool takesSafari) => Of(programs.InOrder(Open(takesSafari)));

    private List<Page> Of(IReadOnlyList<MacProgram> browsers)
    {
        var pages = new List<Page>();
        var window = 0;
        foreach (var program in browsers.Where(b => programs.ConsentOf(b, asks: false) == MacConsent.Given))
        {
            // Those of a browser whose windows keep changing are left out this time. It only counts, so that it is known to be open.
            var its = Read(program, window) ?? Read(program, window) ?? [Hidden(program, window)];
            pages.AddRange(its);
            window = its.Count == 0 ? window : its[^1].Window + 1;
        }

        return pages;
    }

    private static Page Hidden(MacProgram program, int window) => new("", "", NameOf(program.Name), window, IsShown: true, IsHeard: false, IsPrivate: true);

    /// <summary>
    /// The tabs of one browser. The windows are asked for by their number from the front, and that changes when
    /// one is opened, closed or brought to the front. Then a private one could be taken for another, so what
    /// was read only counts when the windows are the same afterwards. Null when they aren't.
    /// </summary>
    /// <param name="window">The number of its first one here.</param>
    private List<Page>? Read(MacProgram program, int window)
    {
        var isSafari = program.Name == Safari;
        var (tab, address) = isSafari ? ("bTab", "pURL") : ("CrTb", "URL ");
        var pages = new List<Page>();
        var ids = All(program, "ID  ");
        var windows = isSafari ? ids : All(program, "mode");
        for (var at = 1; at <= windows.Count; at++, window++)
        {
            if (!isSafari && windows[at - 1] is not "normal")
            {
                // Nothing more is asked about it.
                pages.Add(Hidden(program, window));
                continue;
            }

            var titles = Texts(programs.Ask(program, $"pnam/{tab}:all/cwin:{at}"));
            var addresses = Texts(programs.Ask(program, $"{address}/{tab}:all/cwin:{at}"));
            var shown = programs.Ask(program, isSafari ? $"pidx/cTab/cwin:{at}" : $"acTI/cwin:{at}") is long number ? number : 0;

            // A tab can be opened or closed between the two questions, and then no address may go with another's title.
            var fits = titles.Count == addresses.Count;
            pages.AddRange(titles.Select((t, i) => new Page(t, fits ? addresses[i] : "", NameOf(program.Name), window, IsShown: i + 1 == shown, IsHeard: false, IsPrivate: false)));
        }

        return (isSafari || All(program, "mode").SequenceEqual(windows)) && All(program, "ID  ").SequenceEqual(ids) ? pages : null;
    }

    /// <summary>Something of every window. With one window, some answer with its value and not with a list of one.</summary>
    private List<object?> All(MacProgram program, string what) => programs.Ask(program, what + "/cwin:all") switch { List<object?> all => all, null => [], var one => [one] };

    private static List<string> Texts(object? answer) => answer switch
    {
        List<object?> all => [.. all.Select(t => (t as string ?? "").Trim())],
        string one => [one.Trim()],
        _ => [],
    };

    // ---- What a browser plays, for Now playing.

    private static readonly HashSet<string> _videos = new(StringComparer.Ordinal) { "YouTube", "YouTube TV", "Netflix", "Twitch", "Kick", "Vimeo", "Dailymotion", "Apple TV", "Disney+", "Hulu", "HBO Max", "Prime Video" };

    /// <summary>What plays there goes on while the user looks at other pages of the site, so the address doesn't tell what it is.</summary>
    private static readonly HashSet<string> _anywhere = new(StringComparer.Ordinal)
    {
        "YouTube Music", "Spotify", "SoundCloud", "Apple Music", "Apple Podcasts", "Amazon Music", "Yandex Music", "TIDAL", "Deezer", "Qobuz", "Pandora", "Mixcloud",
        "Audiomack", "TuneIn", "iHeart", "Radio Garden", "SiriusXM", "Audible", "Pocket Casts", "Plex",
    };

    /// <summary>The address is that of one song, video or stream, and not of a page about them.</summary>
    private static bool IsPiece(string address) => Pieces().IsMatch(WebAddresses.Clean(address));

    [GeneratedRegex(@"^https?://(www\.)?(youtu\.be/[\w-]+$|music\.youtube\.com/watch\?v=|youtube\.com/(shorts|live)/[\w-]+|tv\.youtube\.com/watch/|netflix\.com/watch/\d|vimeo\.com/\d+"
        + @"|dailymotion\.com/video/|twitch\.tv/(videos/\d+|(?!(directory|downloads|drops|friends|inventory|jobs|prime|search|settings|store|subscriptions|turbo|videos|wallet)$)\w+$)|kick\.com/[\w-]+/videos/\w"
        + @"|hulu\.com/watch/|disneyplus\.com/([\w-]+/)?(play|video)/|(play\.)?(hbo)?max\.com/(video/)?watch/|crunchyroll\.com/([\w-]+/)?watch/|nebula\.tv/videos/|rumble\.com/v[\w-]+\.html"
        + @"|odysee\.com/@[^/]+/[^/]+|bilibili\.com/video/|nicovideo\.jp/watch/|ted\.com/talks/\w|tiktok\.com/@[^/]+/video/\d|[\w-]+\.bandcamp\.com/track/)")]
    private static partial Regex Pieces();

    /// <summary>The browsers that make a sound now.</summary>
    private IReadOnlyList<MacProgram> HeardNow => programs.Heard(Open(takesSafari: false));

    public Task AllowHeardAsync() => _asking.AskAsync(HeardNow);

    public string WhyNotHeard()
    {
        var heard = HeardNow;
        return heard.Count == 0 ? "" : _asking.WhyNot(heard, NameOf) is { Length: > 0 } why ? why
            : $"{string.Join(" and ", heard.Select(b => NameOf(b.Name)))} plays something, but not which tab it is";
    }

    /// <summary>
    /// What the browsers play. They don't tell which tab makes the sound, so it is only known when
    /// a browser is heard and just one of its tabs is a song or video on a known site. It isn't when
    /// there is a private window, or a site that goes on playing on all its pages, which can be it too.
    /// </summary>
    public IReadOnlyList<Playing> Playing() => [.. HeardNow.Select(b => Choose(Of([b]))).OfType<Playing>()];

    internal static Playing? Choose(IReadOnlyList<Page> pages)
    {
        if (pages.Any(p => p.IsPrivate) || pages.Where(p => p.Title.Length > 0 && IsPiece(p.Address)).Take(2).ToList() is not [var page]
            || pages.Any(p => p != page && _anywhere.Contains(WebSites.OfAddress(p.Address))))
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
