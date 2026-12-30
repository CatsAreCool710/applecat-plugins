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
using NowPlaying;
using Windows.Media;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using State = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace MediaControl;

/// <summary>
/// The players that are open: those that Windows' own media keys work with, and the others by
/// their windows.
/// </summary>
internal static class Players
{
    /// <summary>Windows needs nothing of this. It is the same for every system, though.</summary>
    public static void Start()
    {
    }

    public static void Stop()
    {
    }

    public static string WhyNot(string _) => "";

    public static async Task<IReadOnlyList<IPlayer>> FindAsync()
    {
        var volumes = WindowsVolume.Read();
        var sessions = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var current = sessions.GetCurrentSession()?.SourceAppUserModelId;

        // Windows doesn't promise the same object for a player each time. So it is known by its program, and by its place among those of that program.
        var numbered = sessions.GetSessions().GroupBy(s => s.SourceAppUserModelId ?? "").SelectMany(g => g.Select((s, i) => (Session: s, Id: (g.Key, i))));
        var found = await Task.WhenAll(numbered.OrderByDescending(s => s.Id.Key == current).Select(s => TryAsync(s.Session, s.Id, volumes)));
        List<IPlayer> all = [.. found.OfType<IPlayer>()];
        all.AddRange(WindowsTitles.Find([.. all.Select(p => p.Now.Player)], takesIdle: true)
            .Select(f => new WindowPlayer(f.Window, f.Process, WithVolume(WindowPlayer.Complete(f.Its, f.Window), volumes, out var isMuted, out var mixer), isMuted, mixer)));
        return all;
    }

    private static Playing WithVolume(Playing its, Dictionary<string, (int Volume, bool IsMuted)> volumes, out bool isMuted, out string mixer)
    {
        mixer = MixerName(its, volumes.Keys);
        var isKnown = volumes.TryGetValue(mixer, out var volume);
        isMuted = isKnown && volume.IsMuted;
        return its with { Volume = isKnown ? volume.Volume : null };
    }

    /// <summary>
    /// What a player is called where volumes are, or empty. The sound of a site that is installed as an app
    /// belongs to its browser, and never to another program that happens to have the name of the site.
    /// </summary>
    internal static string MixerName(Playing its, IEnumerable<string> names) =>
        (its.Browser.Length > 0 && !WindowsApps.IsNumber(its.Browser) ? its.Browser : its.Player) is var name && names.Contains(name, StringComparer.OrdinalIgnoreCase) ? name : "";

    /// <summary>One that is stuck gets a moment, so that the others can still be controlled.</summary>
    private static async Task<IPlayer?> TryAsync(Session session, object id, Dictionary<string, (int Volume, bool IsMuted)> volumes)
    {
        try
        {
            return await ReadAsync(session, id, volumes).WaitAsync(TimeSpan.FromMilliseconds(500));
        }
        catch (Exception e) when (e is COMException or TimeoutException)
        {
            // It was closed just now, or doesn't answer.
            return null;
        }
    }

    private static async Task<IPlayer?> ReadAsync(Session session, object key, Dictionary<string, (int Volume, bool IsMuted)> volumes)
    {
        if (session.GetPlaybackInfo() is not { PlaybackStatus: State.Playing or State.Paused or State.Stopped } info || await session.TryGetMediaPropertiesAsync() is not { } media)
        {
            return null;
        }

        static string Clean(string? text) => (text ?? "").Trim();
        var isPlaying = info.PlaybackStatus == State.Playing;
        var time = session.GetTimelineProperties();
        var length = time.EndTime - time.StartTime;
        var speed = info.PlaybackRate ?? 1;

        // Players tell the place only now and then, and it has moved on since.
        var position = time.Position - time.StartTime + (isPlaying && time.LastUpdatedTime.Year > 2000 ? (DateTimeOffset.Now - time.LastUpdatedTime) * speed : TimeSpan.Zero);
        var its = WithVolume(new(Clean(media.Title), session.SourceAppUserModelId is { } id && WindowsHosts.IsPart(id) ? WindowsHosts.Playing() : WindowsApps.NameOf(session.SourceAppUserModelId ?? "") is { Length: > 0 } known ? known : WindowsNames.Of(session.SourceAppUserModelId ?? ""))
        {
            Browser = WindowsApps.BrowserOf(session.SourceAppUserModelId ?? ""),
            Artist = Clean(media.Artist) is { Length: > 0 } artist ? artist : Clean(media.AlbumArtist),
            IsPlaying = isPlaying,
            Speed = speed > 0 ? speed : 1,
            Length = length,
            Position = position < TimeSpan.Zero ? TimeSpan.Zero : length > TimeSpan.Zero && position > length ? length : position,
            IsShuffled = info.IsShuffleActive == true,
            Repeat = info.AutoRepeatMode switch { MediaPlaybackAutoRepeatMode.Track => "repeat track", MediaPlaybackAutoRepeatMode.List => "repeat all", _ => "" },
        }, volumes, out var isMuted, out var mixer);
        return new SessionPlayer(session, key, info.Controls, time.StartTime, its, isMuted, mixer);
    }

    private sealed class SessionPlayer(Session session, object id, GlobalSystemMediaTransportControlsSessionPlaybackControls can, TimeSpan start, Playing now, bool isMuted, string mixer) : IPlayer
    {
        public object Id => id;

        public Playing Now => now;

        public bool IsMuted => isMuted;

        public bool Can(Deed deed) => deed switch
        {
            Deed.Play => can.IsPlayEnabled || can.IsPlayPauseToggleEnabled,
            Deed.Pause => can.IsPauseEnabled || can.IsPlayPauseToggleEnabled,
            Deed.Stop => can.IsStopEnabled,
            Deed.Next => can.IsNextEnabled,
            Deed.Previous => can.IsPreviousEnabled,
            Deed.Seek => can.IsPlaybackPositionEnabled,
            Deed.Shuffle => can.IsShuffleEnabled,
            Deed.Repeat => can.IsRepeatEnabled,
            Deed.Speed => can.IsPlaybackRateEnabled,
            _ => now.Volume is not null,
        };

        public async Task<bool> DoAsync(Order order)
        {
            try
            {
                return order.Deed switch
                {
                    Deed.Play => can.IsPlayEnabled ? await session.TryPlayAsync() : await session.TryTogglePlayPauseAsync(),
                    Deed.Pause => can.IsPauseEnabled ? await session.TryPauseAsync() : await session.TryTogglePlayPauseAsync(),
                    Deed.Stop => await session.TryStopAsync(),
                    Deed.Next => await session.TrySkipNextAsync(),
                    Deed.Previous => await session.TrySkipPreviousAsync(),
                    Deed.Seek => await session.TryChangePlaybackPositionAsync((start + order.Time).Ticks),
                    Deed.Shuffle => await session.TryChangeShuffleActiveAsync(order.IsOn),
                    Deed.Repeat => await session.TryChangeAutoRepeatModeAsync(order.Repeat switch
                    {
                        "track" => MediaPlaybackAutoRepeatMode.Track,
                        "all" => MediaPlaybackAutoRepeatMode.List,
                        _ => MediaPlaybackAutoRepeatMode.None,
                    }),
                    Deed.Speed => await session.TryChangePlaybackRateAsync(order.Speed),
                    Deed.Mute => WindowsVolume.Change(mixer, null, order.IsOn),
                    _ => WindowsVolume.Change(mixer, order.Volume, null),
                };
            }
            catch (COMException)
            {
                // It was closed just now.
                return false;
            }
        }
    }
}
