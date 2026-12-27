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

namespace NowPlaying;

/// <summary>
/// The names of sites that play music and videos. Others stay unnamed, since where someone is on the
/// web is their own business until they say so.
/// </summary>
internal static class WebSites
{
    /// <summary>By the end of the address. The longest that fits is meant.</summary>
    private static readonly Dictionary<string, string> _byHost = new(StringComparer.OrdinalIgnoreCase)
    {
        ["music.youtube.com"] = "YouTube Music",
        ["youtube.com"] = "YouTube",
        ["youtu.be"] = "YouTube",
        ["youtube-nocookie.com"] = "YouTube",
        ["tv.youtube.com"] = "YouTube TV",
        ["netflix.com"] = "Netflix",
        ["open.spotify.com"] = "Spotify",
        ["spotify.com"] = "Spotify",
        ["soundcloud.com"] = "SoundCloud",
        ["bandcamp.com"] = "Bandcamp",
        ["music.apple.com"] = "Apple Music",
        ["podcasts.apple.com"] = "Apple Podcasts",
        ["tv.apple.com"] = "Apple TV",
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
        ["twitch.tv"] = "Twitch",
        ["kick.com"] = "Kick",
        ["vimeo.com"] = "Vimeo",
        ["dailymotion.com"] = "Dailymotion",
        ["rumble.com"] = "Rumble",
        ["odysee.com"] = "Odysee",
        ["nebula.tv"] = "Nebula",
        ["disneyplus.com"] = "Disney+",
        ["hulu.com"] = "Hulu",
        ["max.com"] = "HBO Max",
        ["hbomax.com"] = "HBO Max",
        ["primevideo.com"] = "Prime Video",
        ["paramountplus.com"] = "Paramount+",
        ["peacocktv.com"] = "Peacock",
        ["crunchyroll.com"] = "Crunchyroll",
        ["plex.tv"] = "Plex",
        ["pluto.tv"] = "Pluto TV",
        ["tubitv.com"] = "Tubi",
        ["bbc.co.uk"] = "BBC",
        ["bbc.com"] = "BBC",
        ["cbc.ca"] = "CBC",
        ["npr.org"] = "NPR",
        ["archive.org"] = "Internet Archive",
        ["ted.com"] = "TED",
        ["tiktok.com"] = "TikTok",
        ["reddit.com"] = "Reddit",
        ["bilibili.com"] = "Bilibili",
        ["nicovideo.jp"] = "Niconico",
    };

    /// <summary>Sites with a page that has another name than its address says. The address is music.amazon and then any country.</summary>
    private static readonly (string Start, string Name)[] _byStart = [("music.amazon.", "Amazon Music"), ("music.yandex.", "Yandex Music")];

    /// <summary>Those whose name is also a word are only known by their address.</summary>
    private static readonly HashSet<string> _words = new(StringComparer.OrdinalIgnoreCase) { "Kick", "Max", "Peacock", "Plex", "Nebula", "TED", "Reddit", "Rumble" };

    private static readonly HashSet<string> _names = new(_byHost.Values.Concat(_byStart.Select(s => s.Name)).Where(n => !_words.Contains(n)), StringComparer.OrdinalIgnoreCase);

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
        var parts = title.Split([" - ", " | ", " \u2013 ", " \u2014 ", " \u2022 ", " \u00B7 "], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? "" : _names.TryGetValue(parts[^1], out var last) ? last : _names.TryGetValue(parts[0], out var first) ? first : "";
    }

    public static bool IsName(string name) => _names.Contains(name) || _words.Contains(name);
}
