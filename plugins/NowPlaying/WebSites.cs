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

using AppleCat.Core;

namespace NowPlaying;

/// <summary>
/// The names of sites that play music and videos. Others stay unnamed, since where someone is on the
/// web is their own business until they say so.
/// </summary>
internal static class WebSites
{
    /// <summary>
    /// Sites that people listen to, by the end of the address. The longest that fits is meant. YouTube
    /// is one, since nothing there tells music from other videos.
    /// </summary>
    private static readonly Dictionary<string, string> _heard = new()
    {
        ["music.youtube.com"] = "YouTube Music",
        ["youtube.com"] = "YouTube",
        ["youtu.be"] = "YouTube",
        ["youtube-nocookie.com"] = "YouTube",
        ["open.spotify.com"] = "Spotify",
        ["spotify.com"] = "Spotify",
        ["soundcloud.com"] = "SoundCloud",
        ["bandcamp.com"] = "Bandcamp",
        ["music.apple.com"] = "Apple Music",
        ["podcasts.apple.com"] = "Apple Podcasts",
        ["tidal.com"] = "TIDAL",
        ["deezer.com"] = "Deezer",
        ["qobuz.com"] = "Qobuz",
        ["pandora.com"] = "Pandora",
        ["mixcloud.com"] = "Mixcloud",
        ["audiomack.com"] = "Audiomack",
        ["last.fm"] = "Last.fm",
        ["tunein.com"] = "TuneIn",
        ["iheart.com"] = "iHeart",
        ["radio.garden"] = "Radio Garden",
        ["siriusxm.com"] = "SiriusXM",
        ["audible.com"] = "Audible",
        ["pocketcasts.com"] = "Pocket Casts",
        ["bbc.co.uk"] = "BBC",
        ["bbc.com"] = "BBC",
        ["cbc.ca"] = "CBC",
        ["npr.org"] = "NPR",
        ["archive.org"] = "Internet Archive",
        ["reddit.com"] = "Reddit",
    };

    /// <summary>The same for sites with films, shows and other videos.</summary>
    private static readonly Dictionary<string, string> _watched = new()
    {
        ["tv.youtube.com"] = "YouTube TV",
        ["netflix.com"] = "Netflix",
        ["disneyplus.com"] = "Disney+",
        ["hulu.com"] = "Hulu",
        ["max.com"] = "HBO Max",
        ["hbomax.com"] = "HBO Max",
        ["primevideo.com"] = "Prime Video",
        ["tv.apple.com"] = "Apple TV",
        ["paramountplus.com"] = "Paramount+",
        ["peacocktv.com"] = "Peacock",
        ["discoveryplus.com"] = "discovery+",
        ["crunchyroll.com"] = "Crunchyroll",
        ["hidive.com"] = "HIDIVE",
        ["starz.com"] = "STARZ",
        ["mgmplus.com"] = "MGM+",
        ["amcplus.com"] = "AMC+",
        ["shudder.com"] = "Shudder",
        ["britbox.com"] = "BritBox",
        ["acorn.tv"] = "Acorn TV",
        ["mubi.com"] = "MUBI",
        ["criterionchannel.com"] = "Criterion Channel",
        ["kanopy.com"] = "Kanopy",
        ["hoopladigital.com"] = "hoopla",
        ["curiositystream.com"] = "Curiosity Stream",
        ["nebula.tv"] = "Nebula",
        ["dropout.tv"] = "Dropout",
        ["floatplane.com"] = "Floatplane",
        ["angel.com"] = "Angel",
        ["viki.com"] = "Rakuten Viki",
        ["rakuten.tv"] = "Rakuten TV",
        ["sling.com"] = "Sling TV",
        ["fubo.tv"] = "Fubo",
        ["philo.com"] = "Philo",
        ["directv.com"] = "DIRECTV",
        ["therokuchannel.roku.com"] = "The Roku Channel",
        ["pluto.tv"] = "Pluto TV",
        ["tubitv.com"] = "Tubi",
        ["plex.tv"] = "Plex",
        ["athome.fandango.com"] = "Fandango at Home",
        ["vudu.com"] = "Fandango at Home",
        ["espn.com"] = "ESPN",
        ["dazn.com"] = "DAZN",
        ["abc.com"] = "ABC",
        ["nbc.com"] = "NBC",
        ["cbs.com"] = "CBS",
        ["pbs.org"] = "PBS",
        ["cwtv.com"] = "The CW",
        ["crave.ca"] = "Crave",
        ["gem.cbc.ca"] = "CBC Gem",
        ["itv.com"] = "ITVX",
        ["channel4.com"] = "Channel 4",
        ["nowtv.com"] = "NOW",
        ["stan.com.au"] = "Stan",
        ["binge.com.au"] = "BINGE",
        ["iview.abc.net.au"] = "ABC iview",
        ["hotstar.com"] = "JioHotstar",
        ["sonyliv.com"] = "Sony LIV",
        ["zee5.com"] = "ZEE5",
        ["viu.com"] = "Viu",
        ["canalplus.com"] = "CANAL+",
        ["arte.tv"] = "ARTE",
        ["ardmediathek.de"] = "ARD Mediathek",
        ["svtplay.se"] = "SVT Play",
        ["tv.nrk.no"] = "NRK TV",
        ["twitch.tv"] = "Twitch",
        ["kick.com"] = "Kick",
        ["vimeo.com"] = "Vimeo",
        ["dailymotion.com"] = "Dailymotion",
        ["rumble.com"] = "Rumble",
        ["odysee.com"] = "Odysee",
        ["ted.com"] = "TED",
        ["tiktok.com"] = "TikTok",
        ["bilibili.com"] = "Bilibili",
        ["nicovideo.jp"] = "Niconico",
    };

    private static readonly Dictionary<string, string> _byHost = new(_heard.Concat(_watched), StringComparer.OrdinalIgnoreCase);

    /// <summary>Sites with a page that has another name than its address says. The address is music.amazon and then any country.</summary>
    private static readonly (string Start, string Name)[] _byStart = [("music.amazon.", "Amazon Music"), ("music.yandex.", "Yandex Music")];

    /// <summary>Parts of a site with a name of their own.</summary>
    private static readonly (string Host, string Path, string Name)[] _byPath =
    [
        ("www.amazon.", "/gp/video", "Prime Video"), ("www.amazon.", "/amazon-video", "Prime Video"), ("www.bbc.co.uk", "/iplayer", "BBC iPlayer"), ("www.bbc.co.uk", "/sounds", "BBC Sounds"),
    ];

    /// <summary>Those whose name is also a word, or what a page about something else may end with, are only known by their address.</summary>
    private static readonly HashSet<string> _words = new(StringComparer.OrdinalIgnoreCase)
    {
        "Kick", "Max", "Peacock", "Plex", "Nebula", "TED", "Reddit", "Rumble", "Dropout", "Angel", "Philo", "ESPN", "ABC", "NBC", "CBS", "PBS", "Crave", "NOW", "Stan", "BINGE", "Viu", "Shudder",
    };

    private static readonly HashSet<string> _names = new(_byHost.Values.Concat(_byStart.Select(s => s.Name)).Concat(_byPath.Select(p => p.Name)).Where(n => !_words.Contains(n)), StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> _videos = new(_watched.Values.Concat(["Prime Video", "BBC iPlayer"]), StringComparer.OrdinalIgnoreCase);

    /// <summary>People watch what is on it, rather than listen.</summary>
    public static bool IsWatched(string name) => _videos.Contains(name);

    private static readonly string[] _between = [" - ", " | ", " \u2013 ", " \u2014 ", " \u2022 ", " \u00B7 "];

    /// <summary>
    /// What plays, without the site in its words. When a page doesn't tell what plays, a browser
    /// takes the title of the page, such as Film | Netflix, and the address as the artist.
    /// </summary>
    public static Playing Tidy(Playing playing)
    {
        ArgumentNullException.ThrowIfNull(playing);

        // All of this comes from pages, files and players, and goes into messages.
        playing = playing with
        {
            Title = Phrases.Plain(playing.Title),
            Artist = Phrases.Plain(playing.Artist),
            Album = Phrases.Plain(playing.Album),
            AlbumArtist = Phrases.Plain(playing.AlbumArtist),
            Genre = Phrases.Plain(playing.Genre),
            Subtitle = Phrases.Plain(playing.Subtitle),
            Composer = Phrases.Plain(playing.Composer),
            Publisher = Phrases.Plain(playing.Publisher),
            Comment = Phrases.Plain(playing.Comment),
            Format = Phrases.Plain(playing.Format),
            Site = Phrases.Plain(playing.Site),
            Player = Phrases.Plain(playing.Player),
        };
        var site = playing.Site;
        if (site.Length == 0 && playing.Artist.Contains('.', StringComparison.Ordinal) && !playing.Artist.Any(char.IsWhiteSpace) && OfAddress("https://" + playing.Artist) is { Length: > 0 } its)
        {
            site = its;
            playing = playing with { Site = its, Artist = "", AlbumArtist = playing.AlbumArtist == playing.Artist ? "" : playing.AlbumArtist };
        }

        // YouTube has the songs of record companies on channels such as Ann - Topic.
        const string Topic = " - Topic";
        var isTopic = playing.Artist.EndsWith(Topic, StringComparison.Ordinal) && playing.Artist.Length > Topic.Length;
        return playing with
        {
            Title = WithoutSite(playing.Title, site),
            Artist = isTopic ? playing.Artist[..^Topic.Length] : playing.Artist,
            AlbumArtist = playing.AlbumArtist.EndsWith(Topic, StringComparison.Ordinal) ? playing.AlbumArtist[..^Topic.Length] : playing.AlbumArtist,
        };
    }

    /// <summary>The title of a page without the name of its site, unless there is nothing else.</summary>
    internal static string WithoutSite(string title, string site)
    {
        foreach (var between in site.Length > 0 ? _between : [])
        {
            if (title.EndsWith(between + site, StringComparison.OrdinalIgnoreCase))
            {
                return title[..^(between.Length + site.Length)].Trim() is { Length: > 0 } before ? before : title;
            }

            if (title.StartsWith(site + between, StringComparison.OrdinalIgnoreCase))
            {
                return title[(between.Length + site.Length)..].Trim() is { Length: > 0 } after ? after : title;
            }
        }

        return title;
    }

    /// <summary>The name of the site with this address, or empty when it isn't one of these.</summary>
    public static string OfAddress(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
        {
            return "";
        }

        if (Array.Find(_byStart, s => uri.Host.StartsWith(s.Start, StringComparison.OrdinalIgnoreCase)).Name is { } known)
        {
            return known;
        }

        if (Array.Find(_byPath, p => uri.Host.StartsWith(p.Host, StringComparison.OrdinalIgnoreCase) && uri.AbsolutePath.StartsWith(p.Path, StringComparison.OrdinalIgnoreCase)).Name is { } part)
        {
            return part;
        }

        for (var host = uri.Host; host.Contains('.', StringComparison.Ordinal); host = host[(host.IndexOf('.', StringComparison.Ordinal) + 1)..])
        {
            if (_byHost.TryGetValue(host, out var name))
            {
                return name;
            }
        }

        return "";
    }

    /// <summary>The name of the site at the end of a page's title, as in Song - YouTube, or at its start, as in Disney+ | Film.</summary>
    public static string OfTitle(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        var parts = title.Split(_between, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? "" : _names.TryGetValue(parts[^1], out var last) ? last : _names.TryGetValue(parts[0], out var first) ? first : "";
    }

    public static bool IsName(string name) => _names.Contains(name) || _words.Contains(name);
}
