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

using System.Runtime.InteropServices;
using Windows.Media.Control;

namespace NowPlaying;

/// <summary>
/// Asks Windows, which knows this from every player that its media keys work with, such as music
/// programs and browsers. The others are known by their windows.
/// </summary>
internal static class Players
{
    /// <summary>What a player calls itself to Windows, as a name to read.</summary>
    public static string Name(string id)
    {
        ArgumentNullException.ThrowIfNull(id);

        // An app from the store is Publisher.App_letters!Name, and a program may be Name.exe, Name.more or com.maker.Name.
        var name = id[(id.LastIndexOf('!') + 1)..];
        if (id.Contains('!', StringComparison.Ordinal) && name.Equals("App", StringComparison.OrdinalIgnoreCase))
        {
            // Many are only called App there.
            name = id.Split('_')[0].Split('.')[^1];
        }

        name = name[(name.LastIndexOf('\\') + 1)..];
        name = name.StartsWith("com.", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name.Split('.')[^1] : name.Split('.')[0];
        return name switch
        {
            _ when WindowTitles.Players.TryGetValue(name, out var known) => known,

            // Firefox goes by a number that it makes from its folder. This is the usual one.
            "308046B0AF4A39CB" => "Firefox",
            "MSEdge" or "msedge" => "Edge",
            "ZuneMusic" => "Media Player",
            "ZuneVideo" => "Movies & TV",
            { Length: > 0 } => char.ToUpperInvariant(name[0]) + name[1..],
            _ => "",
        };
    }

    public static string AddressOf(Playing playing) => WindowsBrowsers.AddressOf(playing);

    public static async Task<IReadOnlyList<Playing>> AskAsync()
    {
        var sessions = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var all = new List<Playing>();

        // The one that Windows would control comes first, but it can be paused while another plays.
        var current = sessions.GetCurrentSession();
        var each = sessions.GetSessions().OrderByDescending(s => s.SourceAppUserModelId == current?.SourceAppUserModelId).Select(TryAsync).ToList();
        all.AddRange((await Task.WhenAll(each)).OfType<Playing>());

        all.AddRange(WindowsTitles.Ask([.. all.Select(p => p.Player)]));
        if (all.Count == 0)
        {
            return all;
        }

        var volume = WindowsSound.Volume();
        return [.. (await Task.WhenAll(all.Select(AudioFiles.CompleteAsync))).Select(p => p with { Volume = volume })];
    }

    /// <summary>One that is stuck gets a moment, so that the others are still heard of.</summary>
    private static async Task<Playing?> TryAsync(GlobalSystemMediaTransportControlsSession session)
    {
        try
        {
            return await ReadAsync(session).WaitAsync(TimeSpan.FromMilliseconds(300));
        }
        catch (Exception e) when (e is COMException or TimeoutException)
        {
            // It was closed just now, or doesn't answer.
            return null;
        }
    }

    private static async Task<Playing?> ReadAsync(GlobalSystemMediaTransportControlsSession session)
    {
        if (session.GetPlaybackInfo() is not { } info || await session.TryGetMediaPropertiesAsync() is not { } media)
        {
            return null;
        }

        var isPlaying = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        if (!isPlaying && info.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused)
        {
            return null;
        }

        static string Clean(string? text) => (text ?? "").Trim();
        var time = session.GetTimelineProperties();
        var length = time.EndTime - time.StartTime;
        var speed = info.PlaybackRate ?? 1;

        // Players tell the place only now and then, and it has moved on since.
        var position = time.Position - time.StartTime + (isPlaying && time.LastUpdatedTime.Year > 2000 ? (DateTimeOffset.Now - time.LastUpdatedTime) * speed : TimeSpan.Zero);
        return new(Clean(media.Title), Name(session.SourceAppUserModelId ?? ""))
        {
            Artist = Clean(media.Artist) is { Length: > 0 } artist ? artist : Clean(media.AlbumArtist),
            Album = Clean(media.AlbumTitle),
            AlbumArtist = Clean(media.AlbumArtist),
            Subtitle = Clean(media.Subtitle),
            Genre = string.Join(", ", media.Genres ?? []),
            Number = media.TrackNumber,
            Count = media.AlbumTrackCount,
            Speed = speed,
            Type = media.PlaybackType is { } type && type != Windows.Media.MediaPlaybackType.Unknown ? type.ToString().ToLowerInvariant() : "",
            Length = length,
            Position = position < TimeSpan.Zero ? TimeSpan.Zero : position > length ? length : position,
            IsPlaying = isPlaying,
            IsShuffled = info.IsShuffleActive == true,
            Repeat = info.AutoRepeatMode switch
            {
                Windows.Media.MediaPlaybackAutoRepeatMode.Track => "repeat track",
                Windows.Media.MediaPlaybackAutoRepeatMode.List => "repeat all",
                _ => "",
            },
        };
    }
}
