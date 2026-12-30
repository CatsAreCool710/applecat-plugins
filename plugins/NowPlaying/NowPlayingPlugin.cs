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
using System.IO.Enumeration;
using AppleCat.Core;
using AppleCat.Core.Extensions;

namespace NowPlaying;

/// <summary>
/// Tells what is playing, when the user asks for it. How it is known differs from system to system.
/// </summary>
public sealed class NowPlayingPlugin : IPlugin, IDisposable
{
    /// <summary>How long a variable waits for the players, since that can hold up everything else.</summary>
    private static readonly TimeSpan _patience = TimeSpan.FromMilliseconds(500);

    /// <summary>How long a command does, while everything else goes on.</summary>
    private static readonly TimeSpan _longPatience = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan _fresh = TimeSpan.FromSeconds(1);

    /// <summary>What was known this long ago says nothing about now.</summary>
    private static readonly TimeSpan _stale = TimeSpan.FromSeconds(10);
    private readonly Lock _asking = new();
    private Func<string> _ignored = static () => "";
    private Func<string> _preferred = static () => "";
    private Func<string> _paused = static () => "off";
    private IReadOnlyList<Playing> _last = [];
    private long _askedAt;
    private long _toldAt;

    /// <summary>What is told now, with where it is on the web once that was looked up. Another track may play by the time that it is told.</summary>
    private sealed record Telling(Playing Playing, string? Address = null, string? Site = null);

    private readonly AsyncLocal<Telling?> _told = new();
    private readonly AsyncLocal<IReadOnlyList<Playing>?> _showing = new();

    /// <summary>The user asked for it just now, or is the only one to get it, so the name of a file is fine.</summary>
    private readonly AsyncLocal<bool> _isAskedFor = new();
    private Func<string> _fileNames = static () => "off";
    private bool _isLate;
    private bool _isOver;
    private Exception? _problem;
    private bool _reported;

    /// <summary>A Mac is only offered what its players can tell.</summary>
    internal bool IsMac { get; init; } = OperatingSystem.IsMacOS();

    /// <summary>No player of a Mac tells these, nor which file it plays, where they could be read.</summary>
    private static readonly HashSet<string> _notOnMac = ["subtitle", "channels", "format", "publisher", "place"];

    /// <summary>What the players and browsers of this computer say. Tests have others.</summary>
    internal Func<Task<IReadOnlyList<Playing>>> AskPlayers { get; init; } = Players.AskAsync;

    internal Func<Playing, string> AskAddress { get; init; } = Players.AddressOf;

    internal Func<Playing, string> AskSite { get; init; } = Players.SiteOf;

    internal Func<Task> AllowPlayers { get; init; } = Players.AllowAsync;

    internal Func<string> WhyNot { get; init; } = Players.WhyNot;

    public void Start(Extension applecat)
    {
        ArgumentNullException.ThrowIfNull(applecat);
        applecat.Title = "Now playing";
        applecat.Help = HelpText.All;
        applecat.VariableSpace = "np";
        Players.Start();
        applecat.OnUnload(() => _isOver = true);
        ImmutableArray<(string Name, string Value)> Offered(ImmutableArray<(string Name, string Value)> all) => IsMac ? [.. all.Select(p => (p.Name, Formats.Without(p.Value, _notOnMac)))] : all;
        var format = applecat.AddSetting(new ExtensionSetting("format", "What /np says", _presets[0].Value)
        {
            HasVariables = true,
            Presets = Offered(_presets),
            WhyNot = static text => string.IsNullOrWhiteSpace(text) ? "type something, such as /me is listening to $track" : null,
        });
        var video = applecat.AddSetting(new ExtensionSetting("video_format", "What /np says for a video, or blank for the same", _videoPresets[0].Value) { HasVariables = true, Presets = Offered(_videoPresets) });
        var watched = applecat.AddSetting(new ExtensionSetting("watched_sites", "More sites where I watch rather than listen, such as YouTube", ""));
        string Format() => Now() is { } playing && video().Trim() is { Length: > 0 } its && IsWatched(playing) ? its : format();
        _hasLink = () => $"{format()} {video()}".Contains("link", StringComparison.OrdinalIgnoreCase);
        _asksSite = () => video().Trim().Length > 0;
        _isWatchedToo = site => Names(watched()).Contains(site, StringComparer.OrdinalIgnoreCase);
        _preferred = applecat.AddSetting(new ExtensionSetting("preferred_players", "Players to prefer when several play, first to last, such as Spotify, VLC", ""));
        _ignored = applecat.AddSetting(new ExtensionSetting("ignored_players", "Players to ignore, such as Brave, Edge"));
        _paused = applecat.AddSetting(new ExtensionSetting("paused", "Include what is paused", "off") { Kind = ExtensionSettingKind.Switch });

        _ignoredTitles = applecat.AddSetting(new ExtensionSetting("ignored_titles", "Titles to ignore, one per line (* is a wildcard)", "Advertisement") { Kind = ExtensionSettingKind.Lines });

        _fileNames = applecat.AddSetting(new ExtensionSetting("file_names", "Tell a title that is only the name of a file by itself too", "off") { Kind = ExtensionSettingKind.Switch, Tab = Announcing });

        _isAnnounced = applecat.AddConversationSetting(_announcing);
        if (IsMac)
        {
            applecat.OnSettingChanged((name, where) =>
            {
                if ((name == _announcing.Name && where is not null && _isAnnounced(where) == "on")
                    || (name == "statusbar" && applecat.Read(applecat.OwnSettings.Single(s => s.Name == name)) == "on"))
                {
                    _ = CheckPlayersAsync(applecat, ask: true);
                }
            });
        }

        _after = applecat.AddSetting(new ExtensionSetting("announce_after", "Announce a track once it has played (seconds, so that skipped ones aren't)", "30") { Kind = ExtensionSettingKind.Number, Most = 600, Tab = Announcing });
        _every = applecat.AddSetting(new ExtensionSetting("announce_every", "Announce at most once every (minutes, 0 for every track)", "3") { Kind = ExtensionSettingKind.Number, Most = 120, Tab = Announcing });

        void Add(string name, string about, Func<Playing, string> read, string? onMac = null)
        {
            if (!IsMac || !_notOnMac.Contains(name))
            {
                applecat.AddVariable(name, IsMac ? onMac ?? about : about, () => Now() is { } playing ? read(playing) : "");
            }
        }

        Add("track", "what is playing, such as Artist - Title", p => p.Track);
        Add("artist", "who made what is playing", p => p.Artist);
        Add("title", "the title of what is playing", p => p.Title);
        Add("album", "the album it is on", p => p.Album);
        Add("albumartist", "who made the album", p => p.AlbumArtist);
        Add("composer", "who composed it, when its file is known", p => p.Composer, "who composed it, when Apple Music tells");
        Add("genre", "its genre", p => p.Genre);
        Add("year", "the year it is from, when its file is known", p => p.Year > 0 ? p.Year.ToString(CultureInfo.InvariantCulture) : "", "the year it is from, when Apple Music or Apple TV tells");
        Add("disc", "which disc of the album it is on, when its file is known", p => p.Disc > 0 ? p.Disc.ToString(CultureInfo.InvariantCulture) : "", "which disc of the album it is on, or which season of a show");
        Add("number", "its number on the album", p => p.Number > 0 ? p.Number.ToString(CultureInfo.InvariantCulture) : "");
        Add("length", "how long it is, such as 3:45", p => Length(p.Length));
        Add("position", "how far it has played, such as 1:23", p => p.Length > TimeSpan.Zero ? Length(p.Position) : "");
        Add("remaining", "how much is left of it, such as 2:22", p => Length(p.Length - p.Position));
        Add("progress", "how far it is, such as 1:23/3:45", p => p.Length > TimeSpan.Zero ? $"{(p.Position > TimeSpan.Zero ? Length(p.Position) : "0:00")}/{Length(p.Length)}" : "");
        Add("tracks", "how many tracks the album has", p => p.Count > 0 ? p.Count.ToString(CultureInfo.InvariantCulture) : "");
        Add("subtitle", "its subtitle", p => p.Subtitle);
        Add("bitrate", "its bitrate, such as 320 kbps, when its file is known", p => p.Bitrate > 0 ? $"{p.Bitrate} kbps" : "", "its bitrate, such as 256 kbps, when Apple Music or Apple TV tells");
        Add("samplerate", "its sample rate, such as 44.1 kHz, when its file is known", p => p.SampleRate > 0 ? $"{(p.SampleRate / 1000.0).ToString("0.#", CultureInfo.InvariantCulture)} kHz" : "", "its sample rate, such as 44.1 kHz, when Apple Music or Apple TV tells");
        Add("channels", "stereo, mono or how many channels it has, when its file is known", p => p.Channels switch { <= 0 => "", 1 => "mono", 2 => "stereo", 6 => "5.1", 8 => "7.1", var n => $"{n} channels" });
        Add("format", "the kind of its file, such as MP3, when that is known", p => p.Format);
        Add("bpm", "its beats a minute, when its file says so", p => p.Beats > 0 ? p.Beats.ToString(CultureInfo.InvariantCulture) : "", "its beats a minute, when Apple Music tells");
        Add("publisher", "who published it, when its file says so", p => p.Publisher);
        Add("comment", "the comment in its file", p => p.Comment, "its comment, when Apple Music or Apple TV tells");
        Add("place", "its place in the list of Winamp or WACUP, such as 12/80", p => p.Place > 0 && p.ListLength > 0 ? $"{p.Place}/{p.ListLength}" : "");
        Add("volume", "how loud Windows is, or the player on Linux, such as 40%", p => p.Volume is { } volume ? $"{volume}%" : "", "how loud the player is, such as 40%");
        Add("speed", "how fast it plays, such as 1.5x, when that isn't the usual speed", p => p.Speed is > 0 and not 1 ? p.Speed.ToString("0.##", CultureInfo.InvariantCulture) + "x" : "");
        Add("type", "music, video or image, when the player or site tells", p => IsWatched(p) ? "video" : p.Type, "music or video, when the player or site tells");
        Add("state", "playing or paused", p => p.IsPlaying ? "playing" : "paused");
        Add("percent", "how much of it has played, such as 40%", p => p.Length > TimeSpan.Zero ? (int)(100 * p.Position / p.Length) + "%" : "");
        Add("endsat", "when it will be over by your clock, such as 14:30", p => p.IsPlaying && p.Length > p.Position && p.Speed > 0
            ? Ends(DateTimeOffset.UtcNow, (p.Length - p.Position) / p.Speed, TimeZoneInfo.Local).ToString("t", CultureInfo.CurrentCulture) : "");
        Add("shuffle", "shuffle, when the player plays in any order", p => p.IsShuffled ? "shuffle" : "");
        Add("repeat", "repeat track or repeat all, when the player does that", p => p.Repeat);
        Add("link", "its address on the web, when a browser plays it in the tab that it shows, or when the player tells it on Linux", Address, "its address on the web, when a browser or Spotify plays it");
        Add("player", "the app that plays it, such as Spotify or Brave", p => p.Player);
        Add("site", "the site that it is on, such as YouTube or Netflix, when a browser plays it and the site is a known one", Site);
        Add("playedon", "the site that it is on, or the app that plays it when there is none", p => Site(p) is { Length: > 0 } site ? site : p.Player);
        IEnumerable<string> NamesOfPlayers()
        {
            var ignored = Names(_ignored());
            return All().Select(p => p.Player).Where(p => p.Length > 0 && !ignored.Contains(p, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase);
        }

        applecat.AddVariable("players", "every app that has something open and isn't ignored", () => string.Join(", ", NamesOfPlayers()));
        applecat.AddVariable("others", "the other apps that have something open, beside the one that is told", () =>
        {
            var here = Now()?.Player ?? "";
            return string.Join(", ", NamesOfPlayers().Where(p => !p.Equals(here, StringComparison.OrdinalIgnoreCase)));
        });
        foreach (var name in new[] { "np", "nowplaying" })
        {
            applecat.AddCommand(
                name, "[all, auto on, auto off, auto list, list or settings] [-me]",
                "Tells this channel or chat what is playing. With -me, only you get it. auto tells it each new track, auto list says where that is on, all tells every place where it is on, and list shows what every player has open",
                c => RunAsync(c, applecat, Format),
                (_, words) => words.Count == 1 ? ["all", "auto", "list", "settings", "-me"] : words[1].Equals("auto", StringComparison.OrdinalIgnoreCase) ? ["on", "off", "list"] : null);
        }

        void Offer(string name, string title, string rest) => applecat.AddAction(
            new ExtensionAction(name, title, t => _ = RunAsync(new CommandCall(applecat.App, t.Conversation!, rest), applecat, Format)) { Place = ActionPlace.Extras, Group = "Media", IsFor = t => t.Conversation is not null });
        Offer("hear_playing", "Hear what is playing", "-me");
        Offer("tell_playing", "Tell what is playing", "");
        // Keys, aliases and messages with some of them don't keep everything else waiting.
        applecat.OnVariablesWanted(async names =>
        {
            await RefreshAsync();
            if (Pick(_last) is { } playing)
            {
                _early = new(await LookUpAsync(playing, string.Join(' ', names)), TimeProvider.System.GetTimestamp());
            }
        });
        applecat.AddTimer(_step, () => Watch(applecat, Format), isRepeated: true);
        applecat.OfferStatus("What is playing", "$track[ on $player]", _step, fill => StatusAsync(applecat, fill),
        [
            ("Track and app", "$track[ on $player]"),
            ("Only the track", "$track"),
            ("Track and time", "$track[, $progress]"),
            ("Title and artist", "$title[ by $artist]"),
        ]);
    }

    private bool _checkingPlayers;
    private bool _askAgain;
    private bool _toldWhy;

    /// <summary>Only turning a setting on can ask for permission. A setting kept from last time can still need it.</summary>
    private async Task CheckPlayersAsync(Extension applecat, bool ask)
    {
        if (!IsMac || (!ask && _toldWhy))
        {
            return;
        }

        if (_checkingPlayers)
        {
            _askAgain |= ask;
            return;
        }

        _checkingPlayers = true;
        try
        {
            if (ask)
            {
                await AllowPlayers();
            }

            var why = await Task.Run(WhyNot);
            if (!_isOver && !_askAgain && !_toldWhy && why.Length > 0)
            {
                _toldWhy = true;
                applecat.App.Announcer.Hint($"{why}. Type /np to ask for permission");
            }
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or System.ComponentModel.Win32Exception)
        {
            if (!_isOver)
            {
                applecat.Report(e);
            }
        }
        finally
        {
            _checkingPlayers = false;
            if (_askAgain && !_isOver)
            {
                _askAgain = false;
                _ = CheckPlayersAsync(applecat, ask: true);
            }
        }
    }

    public void Dispose() => Players.Stop();

    /// <summary>
    /// All that there is to tell, each thing once: the track has the artist and title, the progress has
    /// the position and length, and the site and player have where it plays.
    /// </summary>
    private static string Everything(string doing) =>
        $"/me is {doing} $track[ ($subtitle)][ from $album][ by $albumartist][, $year][, disc $disc][, track $number][ of $tracks][, composed by $composer][, $genre][, published by $publisher][, $comment]"
        + "[ ($progress)][, $percent played][, over in $remaining][, $state][, $type][, $format][, $bitrate][, $samplerate][, $channels][, $bpm beats a minute][ at $speed]"
        + "[, $shuffle][, $repeat][, $place in the list][, volume $volume][ on $site][ in $player][, also open: $others][ $link]";

    /// <summary>What /np can say, to begin with. What is in brackets is left out when the player doesn't tell it.</summary>
    private static readonly ImmutableArray<(string Name, string Value)> _presets =
    [
        ("Track and site or app", "/me is listening to $track[ on $playedon]"),
        ("Track and app", "/me is listening to $track[ on $player]"),
        ("Track, site and app", "/me is listening to $track[ on $site][ in $player]"),
        ("Only the track", "/me is listening to $track"),
        ("Track, album and app", "/me is listening to $track[ from $album][ on $player]"),
        ("Track, app and link", "/me is listening to $track[ on $player][ $link]"),
        ("Track, site and link", "/me is listening to $track[ on $playedon][ $link]"),
        ("Only the track and link", "$track[ $link]"),
        ("Track, time and app", "/me is listening to $track[ ($progress)][ on $player]"),
        ("Everything", Everything("listening to")),
    ];

    private static readonly ImmutableArray<(string Name, string Value)> _videoPresets =
    [
        ("Video and site or app", "/me is watching $track[ on $playedon]"),
        ("Video and app", "/me is watching $track[ on $player]"),
        ("Video, site and app", "/me is watching $track[ on $site][ in $player]"),
        ("Only the video", "/me is watching $track"),
        ("Video and link", "/me is watching $track[ $link]"),
        ("Video, site and link", "/me is watching $track[ on $playedon][ $link]"),
        ("Only the video and link", "$track[ $link]"),
        ("Video, time and app", "/me is watching $track[ ($progress)][ on $player]"),
        ("Everything", Everything("watching")),
    ];

    private const string Announcing = "Announcing";
    private static readonly TimeSpan _step = TrackWatch.Step;
    private readonly ExtensionSetting _announcing = new("announce", "Announce new tracks here", "off") { Kind = ExtensionSettingKind.Switch };
    private Func<Conversation, string> _isAnnounced = static _ => "off";
    private Func<string> _ignoredTitles = static () => "";
    private Func<string> _after = static () => "30";
    private Func<string> _every = static () => "3";

    private async Task<bool> RunAsync(CommandCall c, Extension applecat, Func<string> format)
    {
        // This decides who gets the answer, so -me counts beside a comma too.
        var words = c.Rest.ToUpperInvariant().Split([' ', '\t', '\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries).ToList();
        var isOnlyMe = words.RemoveAll(w => w == "-ME") > 0;
        if (isOnlyMe && words.Exists(w => w != "ALL"))
        {
            return Answer(c, "-me only goes with /np, since the rest is told to nobody", false);
        }

        if (words is not (["SETTINGS", ..] or ["AUTO", ..]))
        {
            await AllowPlayers();
        }

        switch (isOnlyMe ? null : words.FirstOrDefault())
        {
            case null:
                await RefreshAsync();
                _isAskedFor.Value = true;
                if (Now() is not { } playing)
                {
                    return Answer(c, await NothingAsync(), false);
                }

                _told.Value = new(playing, Site: await FindSiteAsync(playing));
                var text = format();
                _told.Value = await LookUpAsync(playing, text);
                return !_isOver && await applecat.TellAsync(c.Conversation, text, isOnlyMe);
            case "SETTINGS":
                applecat.OpenSettings();
                return true;
            case "LIST":
                await RefreshAsync();
                var all = _last;
                var ignored = Names(_ignored());
                foreach (var one in all)
                {
                    var note = ignored.Contains(one.Player, StringComparer.OrdinalIgnoreCase) ? " (ignored)" : "";
                    c.Show($"{one.Player}{note}, {(one.IsPlaying ? "playing" : "paused")}: {(IsBrowserNotice(one) ? "unknown track" : one.Track)}");
                }

                return Answer(c, all.Count switch { 0 => await NothingAsync("No player is open"), 1 => "1 player listed", var count => $"{count} players listed" }, all.Count > 0);
            case "ALL":
                return await TellAllAsync(c, applecat, format);
            case "AUTO" when words.ElementAtOrDefault(1) == "LIST":
                var on = Announced(applecat);
                on.ForEach(w => c.Show(Name(w)));
                return Answer(c, on.Count switch { 0 => "New tracks are announced nowhere", 1 => "New tracks are announced in 1 place", var count => $"New tracks are announced in {count} places" }, true);
            case "AUTO" when words.Count > 2 || words.ElementAtOrDefault(1) is not (null or "ON" or "OFF"):
                return Answer(c, "/np auto is followed by on, off or list, or by nothing to change it", false);
            case "AUTO":
                return Auto(c, applecat, words.ElementAtOrDefault(1));
            default:
                return Answer(c, $"/np doesn't know {c.Rest}. Usage: /np [all, auto on, auto off, auto list, list or settings] [-me]", false);
        }
    }

    /// <summary>Why there is nothing to tell.</summary>
    private async Task<string> NothingAsync(string text = "Nothing is playing") =>
        _problem is { } problem ? $"The players can't be asked now: {problem.Message}"
        : _isLate ? "The player didn't answer in time. Try again" : await Task.Run(WhyNot) is { Length: > 0 } why ? why
        : _last.Any(p => IsBrowserNotice(p) && p.IsPlaying && !Names(_ignored()).Contains(p.Player, StringComparer.OrdinalIgnoreCase))
            ? "Firefox doesn't tell what is playing" : text;

    /// <summary>Asks for the site and the address that a text has on another thread. A browser is only asked when it has one, because that makes the browser work for screen readers.</summary>
    private async Task<Telling> LookUpAsync(Playing playing, string text)
    {
        bool Has(string name) => text.Contains(name, StringComparison.OrdinalIgnoreCase);
        return new(playing, playing.Address.Length > 0 ? playing.Address : Has("link") ? await AskForAsync(playing, AskAddress) : null,
            _told.Value?.Site ?? (Has("site") || Has("playedon") ? await AskForAsync(playing, AskSite) : null));
    }

    private static async Task<string> AskForAsync(Playing playing, Func<Playing, string> how)
    {
        var asking = Task.Run(() => how(playing));
        await WaitAsync(asking);
        return asking.IsCompletedSuccessfully ? asking.Result : "";
    }

    /// <summary>What was looked up for a text that is about to be filled in.</summary>
    private volatile LookedUp? _early;

    private sealed record LookedUp(Telling Telling, long At);

    private Telling? Early() => _early is var (telling, at) && TimeProvider.System.GetElapsedTime(at) < TimeSpan.FromSeconds(2) ? telling : null;

    private Telling? Of(Playing playing) => Early() is { } telling && telling.Playing.Track == playing.Track ? telling : null;

    private Func<bool> _hasLink = static () => false;
    private Func<bool> _asksSite = static () => false;
    private Func<string, bool> _isWatchedToo = static _ => false;

    /// <summary>Browsers call everything music, so where it is on the web decides whether it is watched. Null when nothing depends on it.</summary>
    private async Task<string?> FindSiteAsync(Playing playing) =>
        playing.Site.Length > 0 ? playing.Site : _asksSite() && playing.Type != "video" && !WebSites.IsWatched(playing.Player) ? await AskForAsync(playing, AskSite) : null;

    /// <summary>Whether it is a film, show or other video.</summary>
    private bool IsWatched(Playing playing)
    {
        var site = _told.Value?.Site ?? playing.Site;
        site = site.Length > 0 ? site : playing.Player;
        return playing.Type == "video" || WebSites.IsWatched(site) || _isWatchedToo(site);
    }

    /// <summary>Until it is done, or a while has passed. Whether it is, and how it went, is for whoever asks.</summary>
    private static async Task WaitAsync(Task task) => await task.WaitAsync(_longPatience).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);

    /// <summary>For the status bar. The players are asked on another thread, so that the window never waits for them.</summary>
    internal async Task<string?> StatusAsync(Extension applecat, Func<string> fill)
    {
        _isAskedFor.Value = true;
        await RefreshAsync();
        if (_problem is { } problem)
        {
            if (!_reported && !_isOver)
            {
                _reported = true;
                applecat.Report(problem);
            }

            return null;
        }

        _reported = false;
        _ = CheckPlayersAsync(applecat, ask: false);
        _showing.Value = _last;
        if (Pick(_last) is not { } playing)
        {
            return null;
        }

        var format = applecat.OwnSettings.Single(s => s.Name == "statusbar_format");
        _told.Value = await LookUpAsync(playing, applecat.Read(format));
        return fill();
    }

    private static bool Answer(CommandCall c, string text, bool isDone)
    {
        c.App.Announcer.Answer(text);
        return isDone;
    }

    // ---- Announcing each new track, where the user wants that.

    private static List<string> Lines(string text) => [.. text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    private static string Name(Conversation where) => $"{where.Network.Title}/{where.Name}";

    /// <summary>The same for the plugin itself, since two networks can have one name.</summary>
    private static string Key(Conversation where) => $"{where.Network.Config.Id}/{where.Name}";

    private List<Conversation> Announced(Extension applecat) => [.. applecat.App.AllConversations.Where(c => c.IsTalk && _isAnnounced(c) == "on")];

    private static bool CanTell(Conversation where) => where.Network.IsConnected && (where.Kind != ConversationKind.Channel || where.IsIn);

    /// <summary>What plays now, in every place where new tracks are announced.</summary>
    private async Task<bool> TellAllAsync(CommandCall c, Extension applecat, Func<string> format)
    {
        await RefreshAsync();
        _isAskedFor.Value = true;
        if (Now() is not { } playing)
        {
            return Answer(c, await NothingAsync(), false);
        }

        if (!Announced(applecat).Exists(CanTell))
        {
            return Answer(c, "Announcing is on nowhere that you are in now. /np auto turns it on in a channel or private chat", false);
        }

        _told.Value = new(playing, Site: await FindSiteAsync(playing));
        var text = format();
        _told.Value = await LookUpAsync(playing, text);
        if (_isOver)
        {
            return false;
        }

        var (told, missed) = (0, new List<string>());
        foreach (var place in Announced(applecat).FindAll(CanTell))
        {
            if (await applecat.TellAsync(place, text))
            {
                told++;
            }
            else
            {
                missed.Add(Name(place));
            }
        }

        var not = missed.Count > 0 ? $"It couldn't be told in {string.Join(", ", missed)}" : "";
        return Answer(c, told == 0 ? not.Length > 0 ? not : "Told nowhere" : (told == 1 ? "Told in 1 place" : $"Told in {told} places") + (not.Length > 0 ? ". " + not : ""), told > 0);
    }

    private bool Auto(CommandCall c, Extension applecat, string? how)
    {
        var where = c.Conversation;
        if (where.Kind is not (ConversationKind.Channel or ConversationKind.Chat))
        {
            return Answer(c, "New tracks can be announced in a channel or private chat", false);
        }

        var wanted = how switch { "ON" => true, "OFF" => false, _ => _isAnnounced(where) != "on" };
        return applecat.Change(_announcing, where, wanted ? "on" : "off") is { } problem ? Answer(c, problem, false)
            : Answer(c, wanted ? $"New tracks are announced in {where.Title}" : $"New tracks are not announced in {where.Title}", true);
    }

    private readonly TrackWatch _watch = new();
    private Task<IReadOnlyList<Playing>>? _asked;

    /// <summary>Looks what plays now, and tells it where it is time to. They are asked on another thread, and the answer is taken the next time.</summary>
    private void Watch(Extension applecat, Func<string> format)
    {
        var all = applecat.App.AllConversations.Where(c => c.IsTalk).GroupBy(Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var places = _watch.Look(all.Select(c => (c.Key, _isAnnounced(c.Value) == "on")));
        if (places.Count == 0)
        {
            _asked = null;
            _watch.Forget();
            return;
        }

        _ = CheckPlayersAsync(applecat, ask: false);
        if (_asked is { IsCompleted: false })
        {
            return;
        }

        var playing = _asked is { IsCompletedSuccessfully: true } ? Choose(Tellable([.. _asked.Result.Select(WebSites.Tidy)]), _ignored(), takesPaused: false, _ignoredTitles(), _preferred()) : null;
        var hasAnswer = _asked is { IsCompletedSuccessfully: true };
        _asked = Task.Run(AskPlayers);
        if (!hasAnswer)
        {
            return;
        }

        LookAhead(playing);
        var due = _watch.See(playing?.Track, applecat.App.Clock.GetUtcNow(), [.. places.Where(p => CanTell(all[p]))], TimeSpan.FromSeconds(int.Parse(_after(), CultureInfo.InvariantCulture)),
            TimeSpan.FromMinutes(int.Parse(_every(), CultureInfo.InvariantCulture)));
        if (due.Count > 0)
        {
            _ = AnnounceAsync(applecat, playing!, [.. due.Select(p => all[p])], format);
        }
    }

    private string _lookedAt = "";

    /// <summary>
    /// Only the tab in front tells its address, and by the time that a track is announced it can be
    /// another. So it is asked once as the track starts, and what it said is remembered.
    /// </summary>
    private void LookAhead(Playing? playing)
    {
        if (playing is null || playing.Track == _lookedAt || playing.Address.Length > 0)
        {
            return;
        }

        _lookedAt = playing.Track;
        if (_hasLink())
        {
            // How it went doesn't matter, since it is asked again when it is told.
            _ = WaitAsync(Task.Run(() => AskAddress(playing)));
        }
    }

    private async Task AnnounceAsync(Extension applecat, Playing playing, List<Conversation> places, Func<string> format)
    {
        _told.Value = new(playing, Site: await FindSiteAsync(playing));
        var text = format();
        _told.Value = await LookUpAsync(playing, text);
        foreach (var place in places)
        {
            // It can be turned off, or the conversation closed, while the browser was asked.
            if (!_isOver && applecat.App.AllConversations.Contains(place) && _isAnnounced(place) == "on" && CanTell(place))
            {
                await applecat.TellAsync(place, text);
            }
        }
    }

    private static string[] Names(string text) => text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// Of everything that is open, what plays. What is paused only counts when it is wanted and
    /// nothing plays. Of several, the player that comes first in the user's list, and those that
    /// aren't in it come last, in the system's order.
    /// </summary>
    internal static Playing? Choose(IReadOnlyList<Playing> all, string ignored, bool takesPaused, string ignoredTitles = "", string preferred = "")
    {
        var names = Names(ignored);
        var first = Names(preferred);
        var titles = Lines(ignoredTitles);
        var known = all.Where(p => p.Title.Length > 0 && !IsBrowserNotice(p) && !names.Contains(p.Player, StringComparer.OrdinalIgnoreCase)
            && !titles.Exists(t => FileSystemName.MatchesSimpleExpression(t, p.Title) || FileSystemName.MatchesSimpleExpression(t, p.Track)))
            .OrderBy(p => Array.FindIndex(first, n => n.Equals(p.Player, StringComparison.OrdinalIgnoreCase)) is >= 0 and var place ? place : first.Length).ToList();
        return known.Find(p => p.IsPlaying) ?? (takesPaused ? known.FirstOrDefault() : null);
    }

    // The words of this notice depend on the language of the browser.
    private static bool IsBrowserNotice(Playing p) => p.Player.Equals("Firefox", StringComparison.OrdinalIgnoreCase)
        && p.Artist.Length == 0 && p.Album.Length == 0
        && (p.Title.StartsWith(p.Player, StringComparison.OrdinalIgnoreCase) || p.Title.EndsWith(p.Player, StringComparison.OrdinalIgnoreCase));

    internal static DateTime Ends(DateTimeOffset now, TimeSpan left, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(now + left, zone).DateTime;

    internal static string Length(TimeSpan time) => time <= TimeSpan.Zero ? "" : Phrases.Duration(time, DurationStyle.Clock);

    /// <summary>Its address. A browser is only asked for it when a text has it, because that makes the browser work for screen readers.</summary>
    private string Address(Playing playing) => _told.Value?.Address ?? Of(playing)?.Address ?? (playing.Address.Length > 0 ? playing.Address : _showing.Value is null ? Ask(playing, AskAddress) : "");

    /// <summary>The site that it is on. The same goes for it, unless the title of a window tells it.</summary>
    private string Site(Playing playing)
    {
        var site = _told.Value?.Site ?? Of(playing)?.Site ?? (playing.Site.Length > 0 ? playing.Site : _showing.Value is null ? Ask(playing, AskSite) : "");

        // Some sites only say their own name, and Netflix on Netflix says it twice.
        return site.Equals(playing.Title, StringComparison.OrdinalIgnoreCase) || site.Equals(playing.Player, StringComparison.OrdinalIgnoreCase) ? "" : site;
    }

    private static string Ask(Playing playing, Func<Playing, string> how)
    {
        var asking = Task.Run(() => how(playing));
        try
        {
            return asking.Wait(_patience) ? asking.Result : "";
        }
        catch (AggregateException)
        {
            return "";
        }
    }

    private Playing? Now() => _told.Value?.Playing ?? (_isAskedFor.Value ? null : Early()?.Playing) ?? Pick(All());

    private Playing? Pick(IReadOnlyList<Playing> all) => Choose(_isAskedFor.Value ? all : Tellable(all), _ignored(), _paused() == "on", _ignoredTitles(), _preferred());

    /// <summary>What others may hear of by itself, such as in announcements and replies. The name of a file can say something that was never meant for them, so the user decides.</summary>
    private IReadOnlyList<Playing> Tellable(IReadOnlyList<Playing> all) => _fileNames() == "on" ? all : [.. all.Where(p => !p.IsFileName)];

    /// <summary>Asks the players anew, and lets everything else go on meanwhile.</summary>
    private async Task RefreshAsync()
    {
        var asking = Task.Run(AskPlayers);
        await WaitAsync(asking);
        lock (_asking)
        {
            Keep(asking);
        }
    }

    /// <summary>What there was a moment ago is likelier right than nothing at all, when they are late.</summary>
    private void Keep(Task<IReadOnlyList<Playing>> asked)
    {
        _isLate = !asked.IsCompleted;
        _problem = asked.Exception?.GetBaseException();
        if (asked.IsCompletedSuccessfully)
        {
            (_last, _toldAt) = ([.. asked.Result.Select(WebSites.Tidy)], TimeProvider.System.GetTimestamp());
        }
        else if (!_isLate || TimeProvider.System.GetElapsedTime(_toldAt) > _stale)
        {
            // The system can't tell.
            _last = [];
        }

        _askedAt = TimeProvider.System.GetTimestamp();
    }

    /// <summary>What every player has open. One question is enough for all the variables in a text.</summary>
    private IReadOnlyList<Playing> All()
    {
        if (_showing.Value is { } shown)
        {
            return shown;
        }

        lock (_asking)
        {
            if (_askedAt != 0 && TimeProvider.System.GetElapsedTime(_askedAt) < _fresh)
            {
                return _last;
            }

            // Not on the window's own thread, where waiting for it could wait for itself.
            var asking = Task.Run(AskPlayers);
            Task.WaitAny([asking], _patience);
            Keep(asking);
            return _last;
        }
    }
}
