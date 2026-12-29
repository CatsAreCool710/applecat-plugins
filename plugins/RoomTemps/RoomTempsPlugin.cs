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
using System.Text.RegularExpressions;
using AppleCat.Core;
using AppleCat.Core.Extensions;

namespace RoomTemps;

/// <summary>Tells how warm the rooms are that the user has a Sensibo controller in, when they ask for it.</summary>
public sealed partial class RoomTempsPlugin : IPlugin
{
    private const string Announcing = "Announcing";
    private static readonly TimeSpan _step = TimeSpan.FromSeconds(30);

    /// <summary>What a command tells is no older than this. Asking twice in a row asks Sensibo once.</summary>
    private static readonly TimeSpan _justNow = TimeSpan.FromMinutes(1);

    /// <summary>What an announcement tells is no older than this, and after trouble it is tried again so much later.</summary>
    private static readonly TimeSpan _lately = TimeSpan.FromMinutes(5);

    /// <summary>How often the variables get new readings. Sensibo doesn't want programs to ask more often without a need.</summary>
    private static readonly TimeSpan _readEvery = TimeSpan.FromMinutes(15);

    /// <summary>The lowest and highest of today stay current for so long after a message or script had them.</summary>
    private static readonly TimeSpan _usedLately = TimeSpan.FromHours(1);
    private static readonly ImmutableArray<(string Name, string Value)> _presets =
    [
        ("Temperatures", "/me has $temps"),
        ("Temperatures and humidity", "/me has $climates"),
        ("What the rooms feel like", "/me has rooms that feel like $feels"),
        ("Temperatures and air conditioning", "/me has $temps[, and the air conditioning is $acs]"),
        ("Temperatures, with today's lowest and highest", "/me has room temperatures: $today"),
        ("Average, coldest and warmest", "/me has $average on average[, from $coldest][ to $warmest]"),
        ("Each room in your own words, as set below", "/me has $rooms"),
        ("Everything", "/me has $climates[, feeling like $feels][, with the air conditioning $acs][, $average on average][, from $coldest][ to $warmest][. Today: $today]"),
    ];

    private static readonly ImmutableArray<(string Name, string Value)> _roomPresets =
    [
        ("Temperature and room", "$temp in $room"),
        ("Room and temperature", "$room: $temp"),
        ("Room, temperature and humidity", "$room: $temp[, $humidity humidity]"),
        ("Room, temperature, and today's lowest and highest", "$room: $temp[, between $low and $high today]"),
        ("Everything", "$room: $temp[, $humidity humidity][, feels like $feel][, between $low and $high today][, air conditioning $ac][, fan on $fan][, measured $measured]"),
    ];

    private readonly ExtensionSetting _announcing = new("announce", "Announce your room temperatures here", "off") { Kind = ExtensionSettingKind.Switch };

    /// <summary>Where it was announced, and when.</summary>
    private readonly Dictionary<string, DateTimeOffset> _told = new(StringComparer.OrdinalIgnoreCase);
    private Sensibo _sensibo = null!;
    private SiteKey _key = null!;
    private Func<Conversation, string> _isAnnounced = static _ => "off";
    private Func<string> _every = static () => "60";
    private Func<string> _unit = static () => "auto";
    private Func<string> _hidden = static () => "";
    private Func<string> _each = static () => "";
    private volatile IReadOnlyList<Room> _known = [];
    private Task<string?>? _reading;
    private string _keyOfKnown = "";
    private DateTimeOffset _readAt;
    private DateTimeOffset _askedAt;
    private string? _toldAbout;
    private bool _isWatching;
    private bool _hasBegun;
    private bool _isOver;

    /// <summary>The lowest and highest of today by the room's id. It takes a question for each room, so it is only asked for when something tells it.</summary>
    private volatile ImmutableDictionary<string, Extremes> _today = ImmutableDictionary<string, Extremes>.Empty;
    private DateTimeOffset _todayFailedAt;

    /// <summary>When a message or script last had them, in ticks, as any thread may ask for a variable.</summary>
    private long _todayUsedAt;

    /// <summary>It is a command or announcement that fills in the variables. Those ask for what they need themselves.</summary>
    private readonly AsyncLocal<bool> _isOurs = new();

    /// <summary>The room that a command is about, instead of all.</summary>
    private readonly AsyncLocal<string?> _chosen = new();
    private readonly AsyncLocal<bool> _isAtEach = new();

    /// <summary>The conversation that is told, for what the words of each room say about it.</summary>
    private readonly AsyncLocal<Conversation?> _place = new();

    public void Start(Extension applecat)
    {
        ArgumentNullException.ThrowIfNull(applecat);
        applecat.Title = "Room temperatures";
        applecat.Help = HelpText.All;
        applecat.VariableSpace = "roomtemp";
        _sensibo = new Sensibo(q => applecat.SendAsync(q));
        _key = applecat.AddKey(new ExtensionKey("Sensibo")
        {
            Page = Sensibo.SignInPage,
            Command = "roomtemp",
            About = "Whoever has the key can control your air conditioners, so give it to nobody.",
            Check = typed => TryAsync(typed, applecat.App.Clock),
        });

        // Whoever signs out, or takes another account, wants nothing told of the rooms that were known.
        applecat.OnSettingChanged((_, _) =>
        {
            if (_key.Value != _keyOfKnown)
            {
                Forget();
            }
        });
        applecat.OnUnload(() =>
        {
            _isOver = true;
            Forget();
        });
        var format = applecat.AddSetting(new ExtensionSetting("format", "What /roomtemp says", _presets[0].Value)
        {
            HasVariables = true,
            Presets = _presets,
            WhyNot = static text => string.IsNullOrWhiteSpace(text) ? "type something, such as /me has $temps" : null,
        });
        _each = applecat.AddSetting(new ExtensionSetting("room_format", "How $rooms tells each room", _roomPresets[0].Value)
        {
            HasVariables = true,
            Presets = _roomPresets,
            WhyNot = static text => string.IsNullOrWhiteSpace(text) ? "type something, such as $temp in $room" : null,
        });
        var between = applecat.AddSetting(new ExtensionSetting("between", "Between the rooms in $rooms (empty for commas and an and)"));
        _unit = applecat.AddSetting(new ExtensionSetting("unit", "Temperatures in", "auto")
        {
            Kind = ExtensionSettingKind.Choice,
            Choices = ["auto", "C", "F", "both"],
            ChoiceLabels = ["What the Sensibo app uses", "Celsius", "Fahrenheit", "Both"],
        });
        _hidden = applecat.AddSetting(new ExtensionSetting("hidden", "Rooms never to tell about, with commas between them"));
        _isAnnounced = applecat.AddConversationSetting(_announcing);
        _every = applecat.AddSetting(new ExtensionSetting("announce_every", "When announcing is turned on, minutes between announcements", "60") { Kind = ExtensionSettingKind.Number, Least = 10, Most = 1440, Tab = Announcing });

        // Those of one room: the one that is asked for, the one that $rooms is at, or else the first.
        var clock = applecat.App.Clock;
        void One(string name, string about, Func<Room, string> read) => applecat.AddVariable(name, about, () => Told(clock.GetUtcNow()).FirstOrDefault() is { } room ? read(room) : "");
        string Feel(Room room) => room.FeelsLike is { } feels ? Degrees(room, feels) : "";
        string Humidity(Room room) => room.Humidity is { } humidity ? Phrases.Percent(humidity) : "";
        string Cooling(Room room) => room.Conditioner is { } it ? Words.Of(it, UnitOf(room)) : "";
        One("room", "the name of the room. With several, this and all up to $measured are about the one you asked for, or the first", r => r.Name);
        One("temp", "how warm it is, such as 23.4°C", r => Degrees(r, r.Temperature));
        One("humidity", "how humid it is, such as 51%", Humidity);
        One("climate", "both, such as 23.4°C with 51% humidity", Climate);
        One("feel", "how warm it feels, such as 24°C", Feel);
        One("ac", "what its air conditioner is set to, such as cooling to 25°C", Cooling);
        One("mode", "only what that does, such as cooling, heating or off", r => r.Conditioner is { } it ? Words.Mode(it) : "");
        One("target", "only the temperature that it is set to, such as 25°C", r => r.Conditioner is { } it ? Words.Target(it, UnitOf(r)) : "");
        One("fan", "how fast that blows, such as medium low", r => r.Conditioner is { IsOn: true } it ? it.Fan : "");
        One("low", "the lowest of today, such as 18°C", r => Today(applecat, r) is { } today ? Degrees(r, today.With(r.Temperature).Low) : "");
        One("high", "the highest of today", r => Today(applecat, r) is { } today ? Degrees(r, today.With(r.Temperature).High) : "");
        One("measured", "when that was measured, such as 2 minutes ago", r => Phrases.Ago(clock.GetUtcNow() - r.At));

        void All(string name, string about, Func<Room, string> read) => applecat.AddVariable(name, about,
            () => Words.InRooms(Told(clock.GetUtcNow()).Select(r => (r.Name, read(r)))));
        All("temps", "how warm all your rooms are, such as 23.4°C in Bedroom and 21°C in Kitchen. Without a reading from the last half hour, all of these are empty", r => Degrees(r, r.Temperature));
        All("humidities", "how humid all of them are", Humidity);
        All("climates", "how warm and humid all of them are", Climate);
        All("feels", "how warm all of them feel", Feel);
        All("acs", "what all the air conditioners are set to", Cooling);

        applecat.AddVariable("today", "how warm all of them are, with the lowest and highest of today, such as Bedroom is 21°C, between 18°C and 24°C today",
            () => string.Join("; ", Told(clock.GetUtcNow()).Select(r => Words.Today(r.Name, r.Temperature, Today(applecat, r), UnitOf(r)))));

        void Among(string name, string about, Func<IReadOnlyList<Room>, string> read) => applecat.AddVariable(name, about, () => Told(clock.GetUtcNow()).ToList() is { Count: > 0 } rooms ? read(rooms) : "");
        Among("rooms", "every room, in the words that you set for each", rooms => EachIn(applecat, rooms, _each(), between()));
        Among("names", "the names of your rooms", rooms => Phrases.Join(rooms.Select(r => r.Name)));
        Among("count", "how many rooms that is", rooms => rooms.Count.ToString(CultureInfo.InvariantCulture));
        Among("average", "how warm they are on average", rooms => Phrases.Temperature(rooms.Average(r => r.Temperature), UnitOf(rooms[0])));
        Among("coldest", "the coldest of several rooms, such as 19°C in Kitchen", rooms => rooms.Count > 1 && rooms.MinBy(r => r.Temperature) is { } room ? $"{Degrees(room, room.Temperature)} in {room.Name}" : "");
        Among("warmest", "the warmest of several rooms", rooms => rooms.Count > 1 && rooms.MaxBy(r => r.Temperature) is { } room ? $"{Degrees(room, room.Temperature)} in {room.Name}" : "");

        applecat.OfferStatus("Room temperatures", "$temps", TimeSpan.FromMinutes(1), async fill =>
        {
            // Sensibo is asked no more often than the variables need it, and after trouble not each minute.
            if (_key.IsThere && (_key.Value != _keyOfKnown || clock.GetUtcNow() - _askedAt >= _lately))
            {
                await ReadAsync(applecat, _readEvery);
            }

            return _known.Count == 0 ? null : fill();
        },
        [
            ("Temperatures", "$temps"),
            ("Temperatures and humidity", "$climates"),
            ("The average", "$average[ in $count rooms]"),
        ]);
        applecat.AddCommand(
            "roomtemp", "[room, list, auto on, auto off, auto list, signin, signout, or settings] [-me]",
            "Tells this channel or chat how warm your rooms are, from your Sensibo controllers. With -me, only you get it. auto announces it here, list shows all that is known about every room, and signin opens the page of Sensibo where you get the key that it needs, and signout deletes that key here",
            c => RunAsync(c, applecat, format),
            (_, words) => words.Count == 1 ? [.. _known.Where(r => !IsHidden(r)).Select(r => r.Name), "list", "auto", "settings", "-me"]
                : words[1].Equals("auto", StringComparison.OrdinalIgnoreCase) ? ["on", "off", "list"] : ["-me"]);
        void Offer(string name, string title, string command, Func<ActionTarget, bool> isFor) => applecat.AddAction(
            new ExtensionAction(name, title, t => _ = Commands.DoAsync(applecat.App, t.Conversation!, command)) { Place = ActionPlace.Extras, Group = "Room temperatures", IsFor = isFor });
        Offer("hear_roomtemp", "Hear your room temperatures", "/roomtemp -me", static t => t.Conversation is not null);
        Offer("tell_roomtemp", "Tell your room temperatures", "/roomtemp", static t => t.Conversation?.IsTalk == true);
        Offer("signin_roomtemp", "Sign in to Sensibo", "/roomtemp signin", t => t.Conversation is not null && !_key.IsThere);
        applecat.AddTimer(_step, () => _ = WatchAsync(applecat, format), isRepeated: true);
    }

    /// <summary>Each room in the user's words. The variables of one room are about each in turn meanwhile.</summary>
    private string EachIn(Extension applecat, IReadOnlyList<Room> rooms, string format, string between)
    {
        // $rooms in the words for one of them would never end.
        if (_isAtEach.Value || (_place.Value?.Network ?? applecat.App.Networks.FirstOrDefault()) is not { } network)
        {
            return "";
        }

        // In a message with $roomtemp.rooms nobody says where it goes, and another network's nick or account mustn't go there.
        if (_place.Value is null && applecat.App.Networks.Count > 1 && OfNetwork().IsMatch(format))
        {
            return "";
        }

        var before = _chosen.Value;
        _isAtEach.Value = true;
        try
        {
            var told = rooms.Select(r =>
            {
                _chosen.Value = r.Id;
                return Variables.Compose(format, network, _place.Value, applecat.VariableSpace).Text;
            }).Where(t => t.Length > 0).ToList();
            return between.Length > 0 ? string.Join(between.Trim() is "," or ";" ? between.Trim() + " " : $" {between.Trim()} ", told) : Phrases.Join(told);
        }
        finally
        {
            (_isAtEach.Value, _chosen.Value) = (false, before);
        }
    }

    private string UnitOf(Room room) => _unit() is var unit && unit == "auto" ? room.Unit : unit;

    private string Degrees(Room room, double celsius) => Phrases.Temperature(celsius, UnitOf(room));

    private string Climate(Room room) => Degrees(room, room.Temperature) + (room.Humidity is { } humidity ? $" with {Phrases.Percent(humidity)} humidity" : "");

    private static string[] Parts(string names) => names.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Where a name is in the list of those never to tell about. It can have commas itself, so it takes several places then.</summary>
    private static IEnumerable<int> PlacesOf(string[] name, string[] hidden) =>
        name.Length == 0 ? [] : Enumerable.Range(0, Math.Max(0, hidden.Length - name.Length + 1)).Where(i => hidden.Skip(i).Take(name.Length).SequenceEqual(name, StringComparer.OrdinalIgnoreCase));

    private bool IsHidden(Room room) => PlacesOf(Parts(room.Name), Parts(_hidden())).Any();

    /// <summary>Tells the user of names that hide nothing, since one that is spelled another way would be told.</summary>
    private void WarnOfNames(CommandCall c)
    {
        var hidden = Parts(_hidden());
        var known = _known.Select(r => Parts(r.Name)).SelectMany(n => PlacesOf(n, hidden).SelectMany(i => Enumerable.Range(i, n.Length))).ToHashSet();
        var others = hidden.Where((_, i) => !known.Contains(i)).ToList();
        if (_known.Count > 0 && others.Count > 0)
        {
            c.Show($"Among the rooms never to tell about, {Phrases.Join(others)} {(others.Count == 1 ? "is" : "are")} no room of yours");
        }
    }

    private void Forget()
    {
        (_known, _keyOfKnown, _readAt) = ([], "", default);
        _today = ImmutableDictionary<string, Extremes>.Empty;
    }

    /// <summary>What is known is still of the account that the user is signed in to.</summary>
    private bool IsCurrent => !_isOver && _keyOfKnown.Length > 0 && _key.Value == _keyOfKnown;

    /// <summary>The rooms that are told about now: those that the user doesn't keep to themselves, with a reading that still counts.</summary>
    private IEnumerable<Room> Told(DateTimeOffset now) => !IsCurrent ? [] : _known.Where(r => r.IsNow(now) && !IsHidden(r) && (_chosen.Value is not { } chosen || r.Id == chosen));

    /// <summary>What is known of today in a room. Whoever asks from outside gets it, and keeps it current for a while.</summary>
    private Extremes? Today(Extension applecat, Room room)
    {
        if (!_isOurs.Value)
        {
            Interlocked.Exchange(ref _todayUsedAt, applecat.App.Clock.GetUtcNow().UtcTicks);
        }

        return KnownToday(applecat, room);
    }

    private Extremes? KnownToday(Extension applecat, Room room) =>
        _today.GetValueOrDefault(room.Id) is { } it && it.Day == DateOnly.FromDateTime(applecat.App.Clock.GetLocalNow().DateTime) ? it : null;

    private bool TellsToday(string format) => OfToday().IsMatch(format) || (EveryRoom().IsMatch(format) && OfToday().IsMatch(_each()));

    [GeneratedRegex(@"\$\{?(roomtemp\.)?(today|low|high)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OfToday();

    [GeneratedRegex(@"\$\{?(roomtemp\.)?rooms\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EveryRoom();

    /// <summary>What is about one network, and not about another.</summary>
    [GeneratedRegex(@"\$\{?(N|Y|account|usermode|A|network|S|lag|R|connected|bouncer|awaytime)\b", RegexOptions.CultureInvariant)]
    private static partial Regex OfNetwork();

    /// <summary>It counts beside a comma too, since it decides who gets the answer.</summary>
    [GeneratedRegex(@"(?:^|[\s,]+)-me(?=$|[\s,])[\s,]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OnlyMe();

    /// <summary>Asks for the lowest and highest of today in the rooms that are told about, unless it did lately. Returns what went wrong. The rooms are told without it then.</summary>
    private async Task<string?> ReadTodayAsync(Extension applecat)
    {
        var key = _keyOfKnown;
        foreach (var room in Told(applecat.App.Clock.GetUtcNow()).ToList())
        {
            if (KnownToday(applecat, room) is { } known && applecat.App.Clock.GetUtcNow() - known.At < _readEvery)
            {
                continue;
            }

            var (today, problem, isRefused) = await _sensibo.AskTodayAsync(room.Id, key, applecat.App.Clock);
            if (key != _keyOfKnown || !IsCurrent)
            {
                return null;
            }

            if (problem is not null || isRefused)
            {
                _todayFailedAt = applecat.App.Clock.GetUtcNow();
                return problem ?? _key.Refused;
            }

            // A day without any reading yet begins with the one of now.
            var now = applecat.App.Clock.GetUtcNow();
            _today = _today.SetItem(room.Id, today ?? new(DateOnly.FromDateTime(applecat.App.Clock.GetLocalNow().DateTime), room.Temperature, room.Temperature, now));
        }

        return null;
    }

    /// <summary>Asks Sensibo, unless what is known is young enough. Returns what went wrong. Everything here is on the window's thread, so who asks meanwhile gets the same answer.</summary>
    private async Task<string?> ReadAsync(Extension applecat, TimeSpan atMost)
    {
        var key = _key.Value;
        if (key == _keyOfKnown && key.Length > 0 && applecat.App.Clock.GetUtcNow() - _readAt < atMost)
        {
            return null;
        }

        // What is asked with another key says nothing about this one.
        while (_reading is { } other && key != _keyOfKnown)
        {
            await other;
            _reading = _reading == other ? null : _reading;
        }

        var reading = _reading ??= AskAsync();
        try
        {
            return await reading;
        }
        finally
        {
            _reading = _reading == reading ? null : _reading;
        }

        async Task<string?> AskAsync()
        {
            _askedAt = applecat.App.Clock.GetUtcNow();
            if (key != _keyOfKnown)
            {
                // Those are the rooms of another account.
                (_known, _keyOfKnown, _readAt) = ([], key, default);
                _today = ImmutableDictionary<string, Extremes>.Empty;
            }

            var (rooms, problem) = await _sensibo.AskAsync(key, applecat.App.Clock);
            if (_key.Value != key)
            {
                return _key.IsThere ? "The Sensibo key was changed meanwhile. Try again" : _key.Missing;
            }

            if (_isOver)
            {
                return "The plugin was unloaded meanwhile";
            }

            if (rooms is not null)
            {
                (_known, _readAt) = (rooms, applecat.App.Clock.GetUtcNow());
            }

            return rooms is null ? problem ?? _key.Refused : null;
        }
    }

    /// <summary>Tries a key that the user gave, before it is kept.</summary>
    private async Task<KeyCheck> TryAsync(string typed, TimeProvider clock)
    {
        var (rooms, problem) = await _sensibo.AskAsync(typed, clock);
        return rooms is null ? new(problem is null ? false : null, problem ?? "")
            : new(true, rooms.Count == 0 ? "Your account has no room with a temperature" : $"Your rooms: {Phrases.Join(rooms.Select(r => r.Name))}");
    }

    private static bool Answer(CommandCall c, string text, bool isDone)
    {
        c.App.Announcer.Answer(text);
        return isDone;
    }

    private async Task<bool> RunAsync(CommandCall c, Extension applecat, Func<string> format)
    {
        var isOnlyMe = OnlyMe().IsMatch(c.Rest);
        var rest = string.Join(' ', OnlyMe().Replace(c.Rest, " ").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        switch (rest.ToLowerInvariant())
        {
            case "settings":
                applecat.OpenSettings();
                return true;
            case "auto list":
                var on = applecat.App.Conversations.Where(w => w.IsTalk && _isAnnounced(w) == "on").ToList();
                on.ForEach(w => c.Show(NameOf(w)));
                return Answer(c, on.Count switch { 0 => "Your room temperatures are announced nowhere", 1 => "Your room temperatures are announced in 1 place", var count => $"Your room temperatures are announced in {count} places" }, true);
            case "auto" or "auto on" or "auto off":
                return Auto(c, applecat, rest.Length > 4 ? rest[5..].ToLowerInvariant() : null);
        }

        if (!_key.IsThere)
        {
            return Answer(c, _key.Missing, false);
        }

        if (await ReadAsync(applecat, _justNow) is { } problem)
        {
            return Answer(c, problem, false);
        }

        if (_known.Count == 0)
        {
            return Answer(c, "Sensibo knows no room with a temperature in your account", false);
        }

        if (rest.Equals("list", StringComparison.OrdinalIgnoreCase))
        {
            return List(c);
        }

        if (rest.Length > 0)
        {
            var fitting = _known.Where(r => r.Name.Equals(rest, StringComparison.OrdinalIgnoreCase)).ToList();
            fitting = fitting.Count > 0 ? fitting : [.. _known.Where(r => r.Name.Contains(rest, StringComparison.OrdinalIgnoreCase))];
            if (fitting is not [var room])
            {
                return Answer(c, fitting.Count == 0 ? $"You have no room {rest}. Your rooms: {Phrases.Join(_known.Select(r => r.Name))}" : $"More than one room fits {rest}: {Phrases.Join(fitting.Select(r => r.Name))}", false);
            }

            if (IsHidden(room))
            {
                return Answer(c, $"{room.Name} is one of the rooms never to tell about. /roomtemp list shows it to you alone", false);
            }

            if (!room.IsNow(c.App.Clock.GetUtcNow()))
            {
                return Answer(c, $"The controller in {room.Name} isn't connected", false);
            }

            _chosen.Value = room.Id;
        }

        _isOurs.Value = true;
        if (TellsToday(format()) && await ReadTodayAsync(applecat) is { } missing)
        {
            c.Show($"Today's lowest and highest are missing. {missing}");
        }

        if (!IsCurrent)
        {
            return !_isOver && Answer(c, _key.IsThere ? "The Sensibo key was changed meanwhile. Try again" : _key.Missing, false);
        }

        // Nothing goes to the conversation when there is nothing to tell.
        _place.Value = c.Conversation;
        return Told(c.App.Clock.GetUtcNow()).Any() ? await applecat.TellAsync(c.Conversation, format(), isOnlyMe)
            : Answer(c, _known.All(IsHidden) ? "All of your rooms are ones never to tell about" : "None of your controllers is connected", false);
    }

    private bool List(CommandCall c)
    {
        var now = c.App.Clock.GetUtcNow();
        foreach (var room in _known)
        {
            string[] parts = room.IsNow(now)
                ?
                [
                    Degrees(room, room.Temperature), room.Humidity is { } humidity ? $"{Phrases.Percent(humidity)} humidity" : "", room.FeelsLike is { } feels ? $"feels like {Degrees(room, feels)}" : "",
                    room.Conditioner is { } it ? $"air conditioning {Words.Of(it, UnitOf(room))}{(it.IsOn && it.Fan.Length > 0 ? $" with the fan on {it.Fan}" : "")}" : "",
                    room.React is { } react ? Words.Of(react, UnitOf(room)) : "", room.NeedsCleaning ? "the filter needs cleaning" : "",
                ]
                : [$"not connected, last reading {Phrases.Ago(now - room.At)}"];
            c.Show($"{room.Name}: {string.Join(", ", parts.Append(IsHidden(room) ? "never told" : "").Where(p => p.Length > 0))}");
        }

        WarnOfNames(c);
        return Answer(c, $"{Phrases.Count(_known.Count, "room")} listed", true);
    }

    // ---- Announcing it, where the user wants that.

    private static string NameOf(Conversation where) => $"{where.Network.Title}/{where.Name}";

    /// <summary>The same for the plugin itself, since two networks can have one name.</summary>
    private static string KeyOf(Conversation where) => $"{where.Network.Config.Id}/{where.Name}";

    private bool Auto(CommandCall c, Extension applecat, string? how)
    {
        var where = c.Conversation;
        if (where.Kind is not (ConversationKind.Channel or ConversationKind.Chat))
        {
            return Answer(c, "Your room temperatures can be announced in a channel or private chat", false);
        }

        var isWanted = how is null ? _isAnnounced(where) != "on" : how == "on";
        if (isWanted && !_key.IsThere)
        {
            return Answer(c, _key.Missing, false);
        }

        if (isWanted)
        {
            WarnOfNames(c);
        }

        return applecat.Change(_announcing, where, isWanted ? "on" : "off") is { } problem ? Answer(c, problem, false)
            : Answer(c, isWanted ? $"Your room temperatures are announced in {where.Title} every {_every()} minutes" : $"Your room temperatures are not announced in {where.Title}", true);
    }

    /// <summary>Announces it where it is time to, and keeps the variables current.</summary>
    private async Task WatchAsync(Extension applecat, Func<string> format)
    {
        List<Conversation> Due()
        {
            var now = applecat.App.Clock.GetUtcNow();
            var every = TimeSpan.FromMinutes(int.Parse(_every(), CultureInfo.InvariantCulture));
            return [.. applecat.App.Conversations.Where(c => c.IsTalk && _isAnnounced(c) == "on" && c.Network.IsConnected && (c.Kind != ConversationKind.Channel || c.IsIn)
                && (!_told.TryGetValue(KeyOf(c), out var before) || now - before >= every))];
        }

        if (_isWatching || _key.Value is not { Length: > 0 } key)
        {
            return;
        }

        if (!_hasBegun)
        {
            // Where it was on already, it was told not long ago as far as anyone knows. AppleCat can start often.
            _hasBegun = true;
            foreach (var where in applecat.App.Conversations.Where(w => w.IsTalk && _isAnnounced(w) == "on"))
            {
                _told[KeyOf(where)] = applecat.App.Clock.GetUtcNow();
            }
        }

        _isWatching = true;
        try
        {
            var isDue = Due().Count > 0;
            if (key != _keyOfKnown || applecat.App.Clock.GetUtcNow() - _askedAt >= (isDue ? _lately : _readEvery))
            {
                var problem = await ReadAsync(applecat, isDue ? _lately : _readEvery);

                // Someone who waits for announcements hears once why there are none.
                if (problem == _key.Refused && isDue && _toldAbout != key)
                {
                    applecat.App.Announcer.Answer(problem);
                    _toldAbout = key;
                }
            }

            _isOurs.Value = true;
            var at = applecat.App.Clock.GetUtcNow();
            var isUsed = at - new DateTimeOffset(Interlocked.Read(ref _todayUsedAt), TimeSpan.Zero) < _usedLately;
            if (at - _todayFailedAt >= _lately && (isUsed || (isDue && at - _readAt <= _lately && TellsToday(format()))))
            {
                await ReadTodayAsync(applecat);
            }

            // The user can sign out while Sensibo is asked.
            if (applecat.App.Clock.GetUtcNow() is var now && (!IsCurrent || now - _readAt > _lately || !Told(now).Any()))
            {
                return;
            }

            foreach (var where in Due())
            {
                _told[KeyOf(where)] = now;
                _place.Value = where;
                _ = applecat.TellAsync(where, format());
            }
        }
        finally
        {
            _isWatching = false;
        }
    }
}
