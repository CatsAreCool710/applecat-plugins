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

using System.Globalization;
using AppleCat.Core.Extensions;
using Windows.Media.Control;

namespace NowPlaying;

/// <summary>
/// Tells what is playing, when the user asks for it. Windows knows this from every player that its
/// media keys work with, such as music programs and browsers.
/// </summary>
public sealed class NowPlayingPlugin : IPlugin
{
    private static readonly TimeSpan _patience = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan _fresh = TimeSpan.FromSeconds(1);
    private readonly Lock _asking = new();
    private Func<string> _ignored = static () => "";
    private Func<string> _paused = static () => "off";
    private IReadOnlyList<Playing> _last = [];
    private long _askedAt;

    public void Start(Extension applecat)
    {
        ArgumentNullException.ThrowIfNull(applecat);
        applecat.Title = "Now playing";
        var format = applecat.AddSetting(new ExtensionSetting("format", "What /np says", "/me is listening to $track")
        {
            WhyNot = static text => string.IsNullOrWhiteSpace(text) ? "type something, such as /me is listening to $track" : null,
        });
        _ignored = applecat.AddSetting(new ExtensionSetting("ignored_players", "Players to ignore, such as Brave, Edge"));
        _paused = applecat.AddSetting(new ExtensionSetting("paused", "Include what is paused", "off") { Kind = ExtensionSettingKind.Switch });

        void Add(string name, string about, Func<Playing, string> read) => applecat.AddVariable(name, about, () => Now() is { } playing ? read(playing) : "");
        Add("track", "what is playing, such as Artist - Title", p => p.Track);
        Add("artist", "who made what is playing", p => p.Artist);
        Add("title", "the title of what is playing", p => p.Title);
        Add("album", "the album it is on", p => p.Album);
        Add("albumartist", "who made the album", p => p.AlbumArtist);
        Add("genre", "its genre", p => p.Genre);
        Add("tracknumber", "its number on the album", p => p.Number > 0 ? p.Number.ToString(CultureInfo.InvariantCulture) : "");
        Add("length", "how long it is, such as 3:45", p => Length(p.Length));
        Add("position", "how far it has played, such as 1:23", p => p.Length > TimeSpan.Zero ? Length(p.Position) : "");
        Add("playstate", "playing or paused", p => p.IsPlaying ? "playing" : "paused");
        Add("player", "the program that plays it", p => p.Player);
        foreach (var name in new[] { "np", "nowplaying" })
        {
            applecat.AddCommand(name, "[-me]", "Tells this conversation what is playing. With -me, only you hear it", async c =>
            {
                if (Now() is not null)
                {
                    return await c.TellAsync(format());
                }

                c.App.Announcer.Answer("Nothing is playing");
                return false;
            });
        }
    }

    /// <summary>What a player calls itself to Windows, as a name to read.</summary>
    public static string PlayerName(string id)
    {
        ArgumentNullException.ThrowIfNull(id);

        // An app from the store is Publisher.App_letters!Name, and a program may be Name.exe or Name.more.
        var name = id[(id.LastIndexOf('!') + 1)..];
        name = name[(name.LastIndexOf('\\') + 1)..].Split('.')[0];
        return name switch
        {
            // Firefox goes by a number that it makes from its folder. This is the usual one.
            "308046B0AF4A39CB" => "Firefox",
            "MSEdge" or "msedge" => "Edge",
            { Length: > 0 } => char.ToUpperInvariant(name[0]) + name[1..],
            _ => "",
        };
    }

    /// <summary>Of everything that is open, what plays. What is paused only counts when it is wanted and nothing plays.</summary>
    internal static Playing? Choose(IReadOnlyList<Playing> all, string ignored, bool takesPaused)
    {
        var names = ignored.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var known = all.Where(p => p.Title.Length > 0 && !names.Contains(p.Player, StringComparer.OrdinalIgnoreCase)).ToList();
        return known.Find(p => p.IsPlaying) ?? (takesPaused ? known.FirstOrDefault() : null);
    }

    internal static string Length(TimeSpan time) => time <= TimeSpan.Zero ? ""
        : time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time:mm\\:ss}" : time.ToString(@"m\:ss", CultureInfo.InvariantCulture);

    private Playing? Now() => Choose(All(), _ignored(), _paused() == "on");

    /// <summary>What every player has open. One question to Windows is enough for all the variables in a text.</summary>
    private IReadOnlyList<Playing> All()
    {
        lock (_asking)
        {
            if (_askedAt != 0 && TimeProvider.System.GetElapsedTime(_askedAt) < _fresh)
            {
                return _last;
            }

            // Not on the window's own thread, where waiting for it could wait for itself.
            var asking = Task.Run(AskAsync);
            try
            {
                _last = asking.Wait(_patience) ? asking.Result : [];
            }
            catch (AggregateException)
            {
                // Windows can't tell.
                _last = [];
            }

            _askedAt = TimeProvider.System.GetTimestamp();
            return _last;
        }
    }

    private static async Task<IReadOnlyList<Playing>> AskAsync()
    {
        var sessions = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var all = new List<Playing>();

        // The one that Windows would control comes first, but it can be paused while another plays.
        foreach (var session in sessions.GetSessions().Prepend(sessions.GetCurrentSession()))
        {
            if (session?.GetPlaybackInfo()?.PlaybackStatus is not { } status || await session.TryGetMediaPropertiesAsync() is not { } media)
            {
                continue;
            }

            var isPlaying = status == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            if (!isPlaying && status != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused)
            {
                continue;
            }

            static string Clean(string? text) => (text ?? "").Trim();
            var time = session.GetTimelineProperties();
            var length = time.EndTime - time.StartTime;

            // Players tell the place only now and then, and it has moved on since.
            var position = time.Position - time.StartTime + (isPlaying && time.LastUpdatedTime.Year > 2000 ? DateTimeOffset.Now - time.LastUpdatedTime : TimeSpan.Zero);
            all.Add(new(Clean(media.Title), PlayerName(session.SourceAppUserModelId ?? ""))
            {
                Artist = Clean(media.Artist) is { Length: > 0 } artist ? artist : Clean(media.AlbumArtist),
                Album = Clean(media.AlbumTitle),
                AlbumArtist = Clean(media.AlbumArtist),
                Genre = string.Join(", ", media.Genres ?? []),
                Number = media.TrackNumber,
                Length = length,
                Position = position < TimeSpan.Zero ? TimeSpan.Zero : position > length ? length : position,
                IsPlaying = isPlaying,
            });
        }

        return all;
    }

    /// <summary>What one player has open.</summary>
    internal sealed record Playing(string Title, string Player)
    {
        public string Artist { get; init; } = "";

        public string Album { get; init; } = "";

        public string AlbumArtist { get; init; } = "";

        public string Genre { get; init; } = "";

        public int Number { get; init; }

        public TimeSpan Length { get; init; }

        public TimeSpan Position { get; init; }

        public bool IsPlaying { get; init; } = true;

        public string Track => Artist.Length > 0 ? $"{Artist} - {Title}" : Title;
    }
}
