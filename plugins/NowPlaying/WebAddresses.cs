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
/// The address of what plays on the web, fit to tell others. What a site adds to an address can be
/// about the person who has it open, so only what leads to the track stays.
/// </summary>
internal static class WebAddresses
{
    private static readonly string[] _private = [".local", ".localhost", ".lan", ".home", ".internal", ".intranet", ".home.arpa", ".test", ".onion"];

    /// <summary>The address without what is personal, or nothing when it doesn't lead others to the track.</summary>
    public static string Clean(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http") || uri.HostNameType != UriHostNameType.Dns
            || !uri.IsDefaultPort || uri.UserInfo.Length > 0 || !uri.Host.Contains('.', StringComparison.Ordinal)
            || _private.Any(p => uri.Host.EndsWith(p, StringComparison.OrdinalIgnoreCase)))
        {
            return "";
        }

        var path = uri.AbsolutePath;
        var video = path == "/watch" ? Video(uri.Query) : "";
        var host = uri.Host.StartsWith("www.", StringComparison.Ordinal) ? uri.Host[4..] : uri.Host;
        if (host is "youtube.com" or "m.youtube.com" or "music.youtube.com")
        {
            return video.Length > 0 ? host.StartsWith("music", StringComparison.Ordinal) ? $"https://{host}/watch?v={video}" : $"https://youtu.be/{video}"
                : path.StartsWith("/shorts/", StringComparison.Ordinal) || path.StartsWith("/live/", StringComparison.Ordinal) ? $"https://youtube.com{path}" : "";
        }

        if (host == "open.spotify.com")
        {
            // Nearly always it shows a playlist or the like, not the track that plays.
            return path.Contains("/track/", StringComparison.Ordinal) || path.Contains("/episode/", StringComparison.Ordinal) ? $"https://{host}{path}" : "";
        }

        return path == "/" ? "" : $"{uri.Scheme}://{uri.Host}{path}{(video.Length > 0 ? "?v=" + video : "")}";
    }

    private static string Video(string query) =>
        query.TrimStart('?').Split('&').FirstOrDefault(p => p.StartsWith("v=", StringComparison.Ordinal))?[2..] is { } id
        && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? id : "";
}
