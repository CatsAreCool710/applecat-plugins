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
using System.Globalization;
using System.Runtime.InteropServices;
using AppleCat.Core;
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
    private bool _isLate;

    public void Start(Extension applecat)
    {
        ArgumentNullException.ThrowIfNull(applecat);
        applecat.Title = "Now playing";
        var format = applecat.AddSetting(new ExtensionSetting("format", "What /np says", _presets[0].Value)
        {
            HasVariables = true,
            Presets = _presets,
            WhyNot = static text => string.IsNullOrWhiteSpace(text) ? "type something, such as /me is listening to $track" : null,
        });
        var video = applecat.AddSetting(new ExtensionSetting("video_format", "What /np says for a video, or blank for the same", _videoPresets[0].Value) { HasVariables = true, Presets = _videoPresets });
        string Format() => Now()?.Type == "video" && video().Trim() is { Length: > 0 } its ? its : format();
        _ignored = applecat.AddSetting(new ExtensionSetting("ignored_players", "Players to ignore, such as Brave, Edge"));
        _paused = applecat.AddSetting(new ExtensionSetting("paused", "Include what is paused", "off") { Kind = ExtensionSettingKind.Switch });

        _places = applecat.AddSetting(new ExtensionSetting("announce_in", "Announce new tracks in, one per line, such as Libera/#music") { Kind = ExtensionSettingKind.Lines, Tab = Announcing });
        _after = applecat.AddSetting(new ExtensionSetting("announce_after", "Announce once it has played (seconds)", "30") { Kind = ExtensionSettingKind.Number, Most = 600, Tab = Announcing });
        _every = applecat.AddSetting(new ExtensionSetting("announce_every", "At most once every (minutes, 0 for every track)", "3") { Kind = ExtensionSettingKind.Number, Most = 120, Tab = Announcing });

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
        Add("remaining", "how much is left of it, such as 2:22", p => Length(p.Length - p.Position));
        Add("progress", "how far it is, such as 1:23/3:45", p => p.Length > TimeSpan.Zero ? $"{(p.Position > TimeSpan.Zero ? Length(p.Position) : "0:00")}/{Length(p.Length)}" : "");
        Add("tracks", "how many tracks the album has", p => p.Count > 0 ? p.Count.ToString(CultureInfo.InvariantCulture) : "");
        Add("subtitle", "its subtitle", p => p.Subtitle);
        Add("speed", "how fast it plays, such as 1.5x, when that isn't the usual speed", p => p.Speed is > 0 and not 1 ? p.Speed.ToString("0.##", CultureInfo.InvariantCulture) + "x" : "");
        Add("mediatype", "music, video or image, when the player tells", p => p.Type);
        Add("playstate", "playing or paused", p => p.IsPlaying ? "playing" : "paused");
        Add("percent", "how much of it has played, such as 40%", p => p.Length > TimeSpan.Zero ? (int)(100 * p.Position / p.Length) + "%" : "");
        Add("endsat", "when it will be over, such as 14:30", p => p.IsPlaying && p.Length > p.Position && p.Speed > 0
            ? (DateTime.Now + ((p.Length - p.Position) / p.Speed)).ToString("t", CultureInfo.CurrentCulture) : "");
        Add("shuffle", "shuffle, when the player plays in any order", p => p.IsShuffled ? "shuffle" : "");
        Add("repeat", "repeat track or repeat all, when the player does that", p => p.Repeat);
        Add("player", "the app that plays it, such as Spotify or Brave", p => p.Player);
        applecat.AddVariable("players", "every app that has something open", () => string.Join(", ", All().Select(p => p.Player).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)));
        foreach (var name in new[] { "np", "nowplaying" })
        {
            applecat.AddCommand(
                name, "[auto on, auto off, list, play, pause, next, previous or settings] [-me]",
                "Tells this conversation what is playing. With -me, only you hear it. auto tells it each new track, list shows what every player has open, "
                    + "play, pause, next and previous are for the player",
                c => RunAsync(c, applecat, Format),
                (_, words) => words.Count == 1 ? ["auto", "list", "play", "pause", "next", "previous", "settings", "-me"] : words[1].Equals("auto", StringComparison.OrdinalIgnoreCase) ? ["on", "off"] : null);
        }

        applecat.AddTimer(_step, () => Watch(applecat, Format), isRepeated: true);
    }

    /// <summary>What /np can say, to begin with. What is in brackets is left out when the player doesn't tell it.</summary>
    private static readonly ImmutableArray<(string Name, string Value)> _presets =
    [
        ("Track and app", "/me is listening to $track[ on $player]"),
        ("Only the track", "/me is listening to $track"),
        ("Track, album and app", "/me is listening to $track[ from $album][ on $player]"),
        ("Track, time and app", "/me is listening to $track[ ($progress)][ on $player]"),
        ("Everything", "/me is listening to $track[ from $album][, track $tracknumber][ of $tracks][, $genre][ ($progress)][ at $speed][, $shuffle][, $repeat][ on $player]"),
    ];

    private static readonly ImmutableArray<(string Name, string Value)> _videoPresets =
    [
        ("Video and app", "/me is watching $track[ on $player]"),
        ("Only the video", "/me is watching $track"),
        ("Video, time and app", "/me is watching $track[ ($progress)][ on $player]"),
    ];

    private const string Announcing = "Announcing";
    private static readonly TimeSpan _step = TimeSpan.FromSeconds(5);
    private Func<string> _places = static () => "";
    private Func<string> _after = static () => "30";
    private Func<string> _every = static () => "3";

    private async Task<bool> RunAsync(CommandCall c, Extension applecat, Func<string> format)
    {
        var words = c.Rest.ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        switch (words.FirstOrDefault())
        {
            case null or "-ME":
                if (Now() is not null)
                {
                    return await c.TellAsync(format());
                }

                return Answer(c, _isLate ? "Windows didn't answer in time. Try again" : "Nothing is playing", false);
            case "SETTINGS":
                applecat.OpenSettings();
                return true;
            case "LIST":
                var all = All();
                foreach (var one in all)
                {
                    c.Show($"{one.Player}, {(one.IsPlaying ? "playing" : "paused")}: {one.Track}");
                }

                return Answer(c, all.Count switch { 0 => "No player is open", 1 => "1 player listed", var count => $"{count} players listed" }, all.Count > 0);
            case "AUTO":
                return Auto(c, applecat, words.ElementAtOrDefault(1));
            case "PLAY" or "PAUSE" or "NEXT" or "PREVIOUS" or "PREV":
                return await ControlAsync(words[0], _ignored()) is { } done ? Answer(c, done, true) : Answer(c, "No player did that", false);
            default:
                return Answer(c, $"/np doesn't know {c.Rest}. Usage: /np [auto on, auto off, list, play, pause, next, previous or settings] [-me]", false);
        }
    }

    private static bool Answer(CommandCall c, string text, bool isDone)
    {
        c.App.Announcer.Answer(text);
        return isDone;
    }

    // ---- Announcing each new track, where the user wants that.

    private static List<string> Lines(string text) => [.. text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    private bool Auto(CommandCall c, Extension applecat, string? how)
    {
        var where = c.Conversation;
        if (where.Kind is not (ConversationKind.Channel or ConversationKind.Chat))
        {
            return Answer(c, "New tracks can be announced in a channel or private chat", false);
        }

        var place = $"{where.Network.Title}/{where.Name}";
        var places = Lines(_places());
        var isOn = places.Contains(place, StringComparer.OrdinalIgnoreCase);
        var wanted = how switch { "ON" => true, "OFF" => false, _ => !isOn };
        if (wanted != isOn)
        {
            places.RemoveAll(p => p.Equals(place, StringComparison.OrdinalIgnoreCase));
            applecat.Change(applecat.OwnSettings.First(s => s.Name == "announce_in"), string.Join('\n', wanted ? places.Append(place) : places));
        }

        return Answer(c, wanted ? $"New tracks are announced in {where.Title}" : $"New tracks are not announced in {where.Title}", true);
    }

    private readonly TrackWatch _watch = new();
    private Task<IReadOnlyList<Playing>>? _asked;

    /// <summary>Looks what plays now, and tells it where it is time to. Windows is asked on another thread, and its answer taken the next time.</summary>
    private void Watch(Extension applecat, Func<string> format)
    {
        var places = Lines(_places());
        if (places.Count == 0)
        {
            _asked = null;
            _watch.Forget();
            return;
        }

        if (_asked is { IsCompleted: false })
        {
            return;
        }

        var playing = _asked is { IsCompletedSuccessfully: true } ? Choose(_asked.Result, _ignored(), takesPaused: false) : null;
        var hasAnswer = _asked is { IsCompletedSuccessfully: true };
        _asked = Task.Run(AskAsync);
        if (!hasAnswer)
        {
            return;
        }

        var due = _watch.See(playing?.Track, applecat.App.Clock.GetUtcNow(), places, TimeSpan.FromSeconds(int.Parse(_after(), CultureInfo.InvariantCulture)),
            TimeSpan.FromMinutes(int.Parse(_every(), CultureInfo.InvariantCulture)));
        foreach (var place in due)
        {
            var slash = place.IndexOf('/', StringComparison.Ordinal);
            if (slash > 0 && applecat.App.Networks.FirstOrDefault(n => n.Title.Equals(place[..slash], StringComparison.OrdinalIgnoreCase)) is { IsConnected: true } network
                && network.Find(place[(slash + 1)..]) is { IsIn: true } where)
            {
                _ = applecat.App.TellAsync(where, format());
            }
        }
    }

    // ---- The player's keys.

    /// <summary>Does it with the player that /np is about, and gives what was done, or null.</summary>
    private static async Task<string?> ControlAsync(string what, string ignored)
    {
        try
        {
            var names = ignored.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var sessions = manager.GetSessions().Where(s => !names.Contains(PlayerName(s.SourceAppUserModelId ?? ""), StringComparer.OrdinalIgnoreCase)).ToList();
            var session = sessions.Find(s => s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing) ?? sessions.FirstOrDefault();
            return session is null ? null : what switch
            {
                "PLAY" => await session.TryPlayAsync() ? "Playing" : null,
                "PAUSE" => await session.TryPauseAsync() ? "Paused" : null,
                "NEXT" => await session.TrySkipNextAsync() ? "Next track" : null,
                _ => await session.TrySkipPreviousAsync() ? "Previous track" : null,
            };
        }
        catch (COMException)
        {
            // It was closed just now.
            return null;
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
                // What there was a moment ago is likelier right than nothing at all.
                _isLate = !asking.Wait(_patience);
                _last = _isLate ? _last : asking.Result;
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
        var current = sessions.GetCurrentSession();
        foreach (var session in sessions.GetSessions().OrderByDescending(s => s.SourceAppUserModelId == current?.SourceAppUserModelId))
        {
            try
            {
                if (await ReadAsync(session) is { } playing)
                {
                    all.Add(playing);
                }
            }
            catch (COMException)
            {
                // It was closed just now. The others still play.
            }
        }

        return all;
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
        return new(Clean(media.Title), PlayerName(session.SourceAppUserModelId ?? ""))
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

    /// <summary>What one player has open.</summary>
    internal sealed record Playing(string Title, string Player)
    {
        public string Artist { get; init; } = "";

        public string Album { get; init; } = "";

        public string AlbumArtist { get; init; } = "";

        public string Genre { get; init; } = "";

        public string Subtitle { get; init; } = "";

        public string Type { get; init; } = "";

        public int Number { get; init; }

        public int Count { get; init; }

        public double Speed { get; init; } = 1;

        public TimeSpan Length { get; init; }

        public TimeSpan Position { get; init; }

        public bool IsPlaying { get; init; } = true;

        public bool IsShuffled { get; init; }

        public string Repeat { get; init; } = "";

        public string Track => Artist.Length > 0 ? $"{Artist} - {Title}" : Title;
    }
}
