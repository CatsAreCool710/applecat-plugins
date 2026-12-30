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
    /// <summary>The address without what is personal, or nothing when it doesn't lead others to the track.</summary>
    public static string Clean(string address) => Track(address) is { Length: > 0 } track ? SafeLinks.Clean(track).Address ?? "" : "";

    private static string Track(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http") || !uri.IsDefaultPort || uri.UserInfo.Length > 0)
        {
            return "";
        }

        var path = uri.AbsolutePath;
        var video = path is "/watch" or "/watch/" ? Video(uri.Query) : "";
        var host = uri.Host.StartsWith("www.", StringComparison.Ordinal) ? uri.Host[4..] : uri.Host;
        if (host is "youtube.com" or "m.youtube.com" or "music.youtube.com" or "youtu.be" or "youtube-nocookie.com")
        {
            // Always in the same way, whichever way it was opened, and with nothing after the video.
            var its = video.Length > 0 ? video : InPath(host, path);
            return its.Length > 0 ? $"https://{(host.StartsWith("music", StringComparison.Ordinal) ? host : "www.youtube.com")}/watch?v={its}" : "";
        }

        // Another site may need the rest of the address to find the right page.
        if (uri.Query.Length > 0 && (SafeLinks.Clean(address).Address is not { } clean
            || new Uri(clean).Query != (video.Length > 0 ? "?v=" + video : "")))
        {
            return "";
        }

        if (host == "open.spotify.com")
        {
            // Nearly always it shows a playlist or the like, not the track that plays.
            return path.Contains("/track/", StringComparison.Ordinal) || path.Contains("/episode/", StringComparison.Ordinal) ? $"https://{host}{path}" : "";
        }

        return path == "/" ? "" : $"{uri.Scheme}://{uri.Host}{path}{(video.Length > 0 ? "?v=" + video : "")}";
    }

    private static string Video(string query) =>
        query.TrimStart('?').Split('&').FirstOrDefault(p => p.StartsWith("v=", StringComparison.Ordinal))?[2..] is { } id && IsVideo(id) ? id : "";

    /// <summary>The video of a short address, such as youtu.be/ID, a short video, a live one or one inside another page.</summary>
    private static string InPath(string host, string path) =>
        path.Split('/', StringSplitOptions.RemoveEmptyEntries) switch
        {
            [var id] when host == "youtu.be" && IsVideo(id) => id,
            ["shorts" or "live" or "embed", var id] when host != "youtu.be" && IsVideo(id) => id,
            _ => "",
        };

    private static bool IsVideo(string id) => id.Length > 0 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
