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
using NowPlaying;

namespace MediaControl;

/// <summary>What the user chose for /media.</summary>
internal sealed record MediaChoices
{
    /// <summary>The player to control, or nothing for whichever plays.</summary>
    public string Player { get; init; } = "";

    public IReadOnlyCollection<string> Ignored { get; init; } = [];

    /// <summary>How far forward and back go, in seconds.</summary>
    public int Step { get; init; } = 10;

    /// <summary>How much louder and quieter are, in percent.</summary>
    public int VolumeStep { get; init; } = 10;

    /// <summary>Waits for the new track, to tell it.</summary>
    public bool TellsTrack { get; init; } = true;
}

/// <summary>What came of a command. An empty text has nothing to tell.</summary>
internal sealed record MediaAnswer(bool IsDone, string Text)
{
    public IReadOnlyList<string> Lines { get; init; } = [];

    /// <summary>The player to control from now on, when that was chosen.</summary>
    public string? Player { get; init; }

    /// <summary>The user wanted to know this, so it is told whatever they chose to hear.</summary>
    public bool IsAsked { get; init; }
}

/// <summary>Understands what comes after /media, and has a player do it.</summary>
#pragma warning disable CA1001 // What it owns has nothing to give back, as long as nobody asks for its wait handle.
internal sealed class MediaCommands(Func<Task<IReadOnlyList<IPlayer>>> find, TimeSpan patience, TimeSpan step, Func<string, string>? whyNot = null)
#pragma warning restore CA1001
{
    /// <summary>What can come after /media, for Tab.</summary>
    public static readonly string[] Words =
    [
        "play", "pause", "toggle", "stop", "next", "prev", "forward", "back", "seek", "volume", "mute", "unmute", "shuffle", "repeat", "speed", "list", "use", "settings",
    ];

    private const string Usage = "Usage: /media [play, pause, toggle, stop, next, prev, forward, back, seek, volume, mute, unmute, shuffle, repeat, speed, list, use or settings] [-player NAME]";

    /// <summary>Two commands in a row must not both go by what there was before the first.</summary>
    private readonly SemaphoreSlim _one = new(1);

    /// <summary>The player that was controlled last. It goes on being the one, such as to play again after a pause.</summary>
    private object? _last;
    private Dictionary<object, (string Player, string Name)> _names = [];

    public async Task<MediaAnswer> RunAsync(string text, MediaChoices choices)
    {
        const string Option = "-player";
        var wanted = choices.Player;
        if ((" " + text + " ").IndexOf($" {Option} ", StringComparison.OrdinalIgnoreCase) is >= 0 and var at)
        {
            wanted = text[Math.Min(text.Length, at + Option.Length)..].Trim();
            text = text[..at];
            if (wanted.Length == 0)
            {
                return new(false, "Type the name of a player after -player. /media list has them");
            }
        }

        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var (what, rest) = (words.FirstOrDefault("").ToLowerInvariant(), string.Join(' ', words.Skip(1)));
        Playing before;
        object id;
        string where;
        MediaAnswer done;
        await _one.WaitAsync().ConfigureAwait(false);
        try
        {
            var all = await FindAsync(choices).ConfigureAwait(false);
            NamePlayers(all);
            if (what == "list")
            {
                return all.Count == 0 ? new(false, Reason("") ?? "No player is open")
                    : new(true, all.Count == 1 ? "1 player listed" : $"{all.Count} players listed") { Lines = [.. all.Select(Describe)], IsAsked = true };
            }

            if (what == "use")
            {
                return (Use(rest, all) is { IsDone: false } none && rest.Length > 0 && Reason(rest) is { } why ? none with { Text = why } : Use(rest, all)) with { IsAsked = true };
            }

            if (Choose(all, wanted) is not { } player)
            {
                return new(false, Reason(wanted) is { } why ? why : wanted.Length > 0 && all.Count > 0 ? $"{wanted} isn't open. /media list has what is" : wanted.Length > 0 ? $"{wanted} isn't open" : "No player is open");
            }

            before = player.Now;
            id = _last = player.Id;
            where = all.Count > 1 ? $", {NameOf(player)}" : "";
            if (what.Length == 0)
            {
                return new(true, Describe(player)) { IsAsked = true };
            }

            done = await DoAsync(player, what, rest, choices).ConfigureAwait(false);
        }
        finally
        {
            _one.Release();
        }

        if (!done.IsDone)
        {
            return done;
        }

        // Outside the lock, so that another command doesn't wait for this one's track.
        if (choices.TellsTrack && what is "next" or "prev" or "previous" or "play" or "toggle" or "pause" && done.Text is "Next track" or "Previous track" or "Playing")
        {
            var after = await ChangedAsync(id, before, choices, isOther: done.Text != "Playing").ConfigureAwait(false);
            if (after is { Title.Length: > 0 })
            {
                return done with { Text = (done.Text == "Playing" ? "Playing: " : "") + after.Track + where };
            }
        }

        return done with { Text = done.Text + where };
    }

    /// <summary>Why a player that is open can't be controlled, or null when that isn't it.</summary>
    private string? Reason(string player) => whyNot?.Invoke(player) is { Length: > 0 } why ? why : null;

    private async Task<List<IPlayer>> FindAsync(MediaChoices choices) =>
        [.. (await find().ConfigureAwait(false)).Where(p => !choices.Ignored.Contains(p.Now.Player, StringComparer.OrdinalIgnoreCase))];

    /// <summary>
    /// The one with this name. Without a name, the one that was controlled last if it plays, then any
    /// that plays, and when all are silent the last one again.
    /// </summary>
    private IPlayer? Choose(List<IPlayer> all, string name)
    {
        if (name.Length > 0)
        {
            return Named(all, name);
        }

        var last = all.Find(p => p.Id.Equals(_last));
        return last?.Now.IsPlaying == true ? last : all.Find(p => p.Now.IsPlaying) ?? last ?? all.FirstOrDefault();
    }

    // Keep the number when the system puts the player that is playing first.
    private void NamePlayers(List<IPlayer> all)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new Dictionary<object, (string Player, string Name)>();
        foreach (var p in all)
        {
            if (_names.TryGetValue(p.Id, out var old) && old.Player == p.Now.Player && used.Add(old.Name))
            {
                names[p.Id] = old;
            }
        }

        foreach (var p in all.Where(p => !names.ContainsKey(p.Id)))
        {
            var name = p.Now.Player;
            for (var i = 2; !used.Add(name); i++)
            {
                name = $"{p.Now.Player} {i}";
            }

            names[p.Id] = (p.Now.Player, name);
        }

        _names = names;
    }

    private string NameOf(IPlayer player) => _names[player.Id].Name;

    private IPlayer? Named(List<IPlayer> all, string name)
    {
        if (name is ['"', .., '"'])
        {
            name = name[1..^1];
        }

        return name.Length == 0 ? null : all.Find(p => NameOf(p).Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? all.Find(p => NameOf(p).StartsWith(name, StringComparison.OrdinalIgnoreCase))
            ?? all.Find(p => NameOf(p).Contains(name, StringComparison.OrdinalIgnoreCase));
    }

    private MediaAnswer Use(string name, List<IPlayer> all) => name.ToUpperInvariant() switch
    {
        "" => new(false, "Type the name of a player, or auto for whichever plays. /media list has them"),
        "AUTO" => new(true, "Whichever player plays is controlled") { Player = "" },
        _ when Named(all, name) is { } known => new(true, $"{NameOf(known)} is controlled from now on") { Player = NameOf(known) },
        _ => new(false, all.Count > 0 ? $"{name} isn't open. /media list has what is" : $"{name} isn't open"),
    };

    private string Describe(IPlayer player)
    {
        var its = player.Now;
        var text = $"{NameOf(player)}, {(its.IsPlaying ? "playing" : its.Title.Length > 0 ? "paused" : "nothing open")}";
        if (its.Title.Length > 0)
        {
            text += ": " + its.Track;
        }

        if (its.Length > TimeSpan.Zero)
        {
            text += $", {Write(its.Position)} of {Write(its.Length)}";
        }

        return text + (player.IsMuted ? ", muted" : its.Volume is { } volume ? $", volume {volume}%" : "") + (its.IsShuffled ? ", shuffle" : "") + (its.Repeat.Length > 0 ? ", " + its.Repeat : "")
            + (its.Speed is 1 ? "" : $", speed {Write(its.Speed)}");
    }

    private static async Task<MediaAnswer> DoAsync(IPlayer player, string what, string rest, MediaChoices choices)
    {
        var its = player.Now;
        switch (what)
        {
            case "toggle":
                return await DoAsync(player, its.IsPlaying ? "pause" : "play", "", choices).ConfigureAwait(false);
            case "play" when its.IsPlaying:
                return new(true, its.Title.Length > 0 ? $"Playing already: {its.Track}" : "Playing already");
            case "play":
                return await TellAsync(player, new(Deed.Play), "Playing").ConfigureAwait(false);
            case "pause" when !its.IsPlaying:
                return new(true, "Paused already");
            case "pause":
                return await TellAsync(player, new(Deed.Pause), "Paused").ConfigureAwait(false);
            case "stop":
                return await TellAsync(player, new(Deed.Stop), "Stopped").ConfigureAwait(false);
            case "next":
                return await TellAsync(player, new(Deed.Next), "Next track").ConfigureAwait(false);
            case "prev" or "previous":
                return await TellAsync(player, new(Deed.Previous), "Previous track").ConfigureAwait(false);
            case "forward" or "back":
                var by = rest.Length == 0 ? TimeSpan.FromSeconds(choices.Step) : ReadTime(rest);
                return by is { } far ? await MoveAsync(player, what == "back" ? -far : far).ConfigureAwait(false) : new(false, NoTime);
            case "seek":
                return await SeekAsync(player, rest).ConfigureAwait(false);
            case "volume":
                return await VolumeAsync(player, rest, choices).ConfigureAwait(false);
            case "unmute" when !player.IsMuted:
                return new(true, "The sound is on already");
            case "mute" or "unmute":
                // Asking again turns the sound back on, as on a keyboard.
                var isOn = what == "mute" && !player.IsMuted;
                return await TellAsync(player, new(Deed.Mute) { IsOn = isOn }, isOn ? "Muted" : "Sound on").ConfigureAwait(false);
            case "shuffle":
                bool? wanted = rest.ToUpperInvariant() switch { "" => !its.IsShuffled, "ON" => true, "OFF" => false, _ => null };
                return wanted is { } shuffles ? await TellAsync(player, new(Deed.Shuffle) { IsOn = shuffles }, shuffles ? "Shuffle on" : "Shuffle off").ConfigureAwait(false)
                    : new(false, "Shuffle is on or off");
            case "repeat":
                var ways = player.Repeats;
                var now = its.Repeat switch { "repeat all" => "all", "repeat track" => "track", _ => "off" };
                var repeat = rest.ToLowerInvariant() switch
                {
                    "" => ways[(ways.ToList().IndexOf(now) + 1) % ways.Count],
                    "one" => "track",
                    "on" => ways[1],
                    var it => it,
                };
                return repeat is "track" or "all" && player.Can(Deed.Repeat) && !ways.Contains(repeat) ? new(false, $"{its.Player} only has repeat {string.Join(" and ", ways)}")
                    : repeat is "off" or "track" or "all" ? await TellAsync(player, new(Deed.Repeat) { Repeat = repeat }, "Repeat " + repeat).ConfigureAwait(false)
                    : new(false, "Repeat is off, track or all");
            case "speed":
                var speed = rest.Equals("normal", StringComparison.OrdinalIgnoreCase) ? 1
                    : double.TryParse(rest.TrimEnd('x', 'X').Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) ? number : 0;
                return speed is >= 0.25 and <= 4 ? await TellAsync(player, new(Deed.Speed) { Speed = speed }, "Speed " + Write(speed)).ConfigureAwait(false)
                    : new(false, "The speed is a number from 0.25 to 4, such as 1.5, or normal");
            default:
                return new(false, $"/media doesn't know {what}. {Usage}");
        }
    }

    private const string NoTime = "That isn't a time. Type seconds, or minutes and seconds such as 1:30";

    private static async Task<MediaAnswer> SeekAsync(IPlayer player, string to)
    {
        var its = player.Now;
        if (to.EndsWith('%'))
        {
            return !int.TryParse(to[..^1], NumberStyles.None, CultureInfo.InvariantCulture, out var percent) || percent > 100 ? new(false, "Type a number from 0 to 100 before the %")
                : its.Length <= TimeSpan.Zero ? new(false, $"{its.Player} doesn't tell how long this is") : await GoAsync(player, its.Length * percent / 100).ConfigureAwait(false);
        }

        var sign = to.FirstOrDefault();
        return ReadTime(sign is '+' or '-' ? to[1..] : to) is not { } time ? new(false, NoTime)
            : sign is '+' or '-' ? await MoveAsync(player, sign == '-' ? -time : time).ConfigureAwait(false) : await GoAsync(player, time).ConfigureAwait(false);
    }

    /// <summary>From where it is now, which not every player tells.</summary>
    private static async Task<MediaAnswer> MoveAsync(IPlayer player, TimeSpan by) =>
        player.Can(Deed.Seek) && player.Now is { Position.Ticks: 0, Length.Ticks: <= 0 } ? new(false, $"{player.Now.Player} doesn't tell where in this it is")
            : await GoAsync(player, player.Now.Position + by).ConfigureAwait(false);

    private static Task<MediaAnswer> GoAsync(IPlayer player, TimeSpan to)
    {
        var length = player.Now.Length;
        to = to < TimeSpan.Zero ? TimeSpan.Zero : length > TimeSpan.Zero && to > length ? length : to;
        return TellAsync(player, new(Deed.Seek) { Time = to }, length > TimeSpan.Zero ? $"{Write(to)} of {Write(length)}" : Write(to));
    }

    private static async Task<MediaAnswer> VolumeAsync(IPlayer player, string to, MediaChoices choices)
    {
        var now = player.Now.Volume;
        if (now is null || to.Length == 0)
        {
            return now is null ? new(false, WhyNot(player, Deed.Volume)) : new(true, !player.IsMuted ? $"Volume {now}%" : now == 0 ? "Muted" : $"Muted, volume {now}%") { IsAsked = true };
        }

        var (sign, text) = to.ToUpperInvariant() switch
        {
            "UP" => ('+', choices.VolumeStep.ToString(CultureInfo.InvariantCulture)),
            "DOWN" => ('-', choices.VolumeStep.ToString(CultureInfo.InvariantCulture)),
            _ => to[0] is '+' or '-' ? (to[0], to[1..]) : (' ', to),
        };
        if (!int.TryParse(text.TrimEnd('%'), NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number > 100)
        {
            return new(false, "The volume is a number from 0 to 100, up or down, or a change such as +5");
        }

        if (sign == '+' && now >= 100)
        {
            return new(true, $"Volume {now}%, that is the most from here") { IsAsked = true };
        }

        number = sign switch { '+' => Math.Min(now.Value + number, 100), '-' => Math.Max(now.Value - number, 0), _ => number };
        return await TellAsync(player, new(Deed.Volume) { Volume = number }, $"Volume {number}%" + (player.IsMuted && now > 0 ? ", still muted" : "")).ConfigureAwait(false);
    }

    private static async Task<MediaAnswer> TellAsync(IPlayer player, Order order, string done) =>
        !player.Can(order.Deed) ? new(false, WhyNot(player, order.Deed))
            : await player.DoAsync(order).ConfigureAwait(false) ? new(true, done) : new(false, $"{player.Now.Player} didn't do that");

    private static string WhyNot(IPlayer player, Deed deed) => player.Now.Player + deed switch
    {
        Deed.Play => " can't play now",
        Deed.Pause => " can't be paused now",
        Deed.Stop => " can't be stopped from here",
        Deed.Next => " has no next track, or doesn't let other programs go there",
        Deed.Previous => " has no previous track, or doesn't let other programs go there",
        Deed.Seek => " doesn't let other programs move within what plays",
        Deed.Volume => " has no volume that can be changed from here now",
        Deed.Mute => " can't be muted from here now",
        Deed.Shuffle => " doesn't let other programs turn shuffle on or off",
        Deed.Repeat => " doesn't let other programs change repeat",
        _ => " doesn't let other programs change its speed",
    };

    /// <summary>What plays once the player has moved on, or null when it doesn't in time.</summary>
    private async Task<Playing?> ChangedAsync(object id, Playing before, MediaChoices choices, bool isOther)
    {
        for (var waited = TimeSpan.Zero; waited < patience; waited += step)
        {
            await Task.Delay(step).ConfigureAwait(false);
            var now = (await FindAsync(choices).ConfigureAwait(false)).Find(p => p.Id.Equals(id))?.Now;

            // The track before can be the same one from its start, when it had played for a while.
            if (now is { Title.Length: > 0 } && (!isOther || now.Track != before.Track || now.Position < before.Position))
            {
                return now;
            }
        }

        return null;
    }

    /// <summary>Seconds, or 1:30, or 1:02:03.</summary>
    internal static TimeSpan? ReadTime(string text)
    {
        var parts = text.Split(':');
        var seconds = 0L;
        foreach (var part in parts)
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number > 86400)
            {
                return null;
            }

            seconds = (seconds * 60) + number;
        }

        return parts.Length <= 3 ? TimeSpan.FromSeconds(seconds) : null;
    }

    private static string Write(double speed) => speed.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Write(TimeSpan time) => time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time:mm\\:ss}" : time.ToString(@"m\:ss", CultureInfo.InvariantCulture);
}
