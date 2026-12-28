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
using AppleCat.Core;
using AppleCat.Core.Extensions;

namespace RoomTemps;

/// <summary>Tells how warm the rooms are that the user has a Sensibo controller in, when they ask for it.</summary>
public sealed class RoomTempsPlugin : IPlugin, IDisposable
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
        ("Temperatures", "/me has $roomtemps"),
        ("Temperatures and humidity", "/me has $roomclimate"),
        ("What the rooms feel like", "/me has rooms that feel like $roomfeels"),
        ("Temperatures, with today's lowest and highest", "/me has room temperatures: $roomtoday"),
        ("Temperatures and air conditioning", "/me has $roomtemps[, and the air conditioning is $roomac]"),
    ];

    private readonly ExtensionSetting _apiKey = new("api_key", "Sensibo API key, from home.sensibo.com/me/api") { Kind = ExtensionSettingKind.Secret };
    private readonly ExtensionSetting _announcing = new("announce", "Announce your room temperatures here", "off") { Kind = ExtensionSettingKind.Switch };

    /// <summary>Where it was announced, and when.</summary>
    private readonly Dictionary<string, DateTimeOffset> _told = new(StringComparer.OrdinalIgnoreCase);
    private readonly Sensibo _sensibo = new();
    private Func<Conversation, string> _isAnnounced = static _ => "off";
    private Func<string> _every = static () => "60";
    private Func<string> _key = static () => "";
    private Func<string> _unit = static () => "auto";
    private Func<string> _hidden = static () => "";
    private volatile IReadOnlyList<Room> _known = [];
    private Task<string?>? _reading;
    private string _keyOfKnown = "";
    private DateTimeOffset _readAt;
    private DateTimeOffset _askedAt;
    private string? _toldAbout;
    private bool _isWatching;

    /// <summary>The lowest and highest of today by the room's id. It takes a question for each room, so it is only asked for when something tells it.</summary>
    private volatile ImmutableDictionary<string, Extremes> _today = ImmutableDictionary<string, Extremes>.Empty;
    private DateTimeOffset _todayFailedAt;

    /// <summary>When a message or script last had $roomtoday, in ticks, as any thread may ask for it.</summary>
    private long _todayUsedAt;

    /// <summary>It is a command or announcement that fills in the variables. Those ask for what they need themselves.</summary>
    private readonly AsyncLocal<bool> _isOurs = new();

    /// <summary>The room that a command is about, instead of all.</summary>
    private readonly AsyncLocal<string?> _chosen = new();

    public void Dispose() => _sensibo.Dispose();

    public void Start(Extension applecat)
    {
        ArgumentNullException.ThrowIfNull(applecat);
        applecat.Title = "Room temperatures";
        _key = applecat.AddSetting(_apiKey);
        var format = applecat.AddSetting(new ExtensionSetting("format", "What /roomtemp says", _presets[0].Value)
        {
            HasVariables = true,
            Presets = _presets,
            WhyNot = static text => string.IsNullOrWhiteSpace(text) ? "type something, such as /me has $roomtemps" : null,
        });
        _unit = applecat.AddSetting(new ExtensionSetting("unit", "Temperatures in", "auto")
        {
            Kind = ExtensionSettingKind.Choice,
            Choices = ["auto", "C", "F", "both"],
            ChoiceLabels = ["What the Sensibo app uses", "Celsius", "Fahrenheit", "Both"],
        });
        _hidden = applecat.AddSetting(new ExtensionSetting("hidden", "Rooms never to tell about, with commas between them"));
        _isAnnounced = applecat.AddConversationSetting(_announcing);
        _every = applecat.AddSetting(new ExtensionSetting("announce_every", "When announcing is turned on, minutes between announcements", "60") { Kind = ExtensionSettingKind.Number, Least = 10, Most = 1440, Tab = Announcing });

        void Add(string name, string about, Func<Room, string> read) => applecat.AddVariable(name, about,
            () => Words.InRooms(Told(applecat.App.Clock.GetUtcNow()).Select(r => (r.Name, read(r)))));
        Add("roomtemps", "how warm your rooms are, such as 23.4°C in Bedroom. Without a reading from the last half hour, all of these are empty", r => Degrees(r, r.Temperature));
        Add("roomhumidity", "how humid they are, such as 51% in Bedroom", r => r.Humidity is { } humidity ? Words.Percent(humidity) : "");
        Add("roomclimate", "both, such as 23.4°C with 51% humidity in Bedroom", Climate);
        Add("roomfeels", "how warm they feel, such as 24°C in Bedroom", r => r.FeelsLike is { } feels ? Degrees(r, feels) : "");
        Add("roomac", "what the air conditioners are set to, such as cooling to 25°C in Bedroom", r => r.Conditioner is { } it ? Words.Of(it, UnitOf(r)) : "");

        applecat.AddVariable("roomtoday", "how warm each room is, with the lowest and highest of today, such as Bedroom is 21°C, between 18°C and 24°C today", () =>
        {
            var now = applecat.App.Clock.GetUtcNow();
            if (!_isOurs.Value)
            {
                Interlocked.Exchange(ref _todayUsedAt, now.UtcTicks);
            }

            return string.Join("; ", Told(now).Select(r => Words.Today(r.Name, r.Temperature, Today(applecat, r), UnitOf(r))));
        });

        applecat.AddCommand(
            "roomtemp", "[room, list, auto on, auto off, auto list, signin, or settings] [-me]",
            "Tells this conversation how warm your rooms are, from your Sensibo controllers. With -me, only you hear it. auto announces it here, list shows all that is known about every room, and signin opens the page of Sensibo where you get the key that it needs",
            c => RunAsync(c, applecat, format),
            (_, words) => words.Count == 1 ? [.. _known.Where(r => !IsHidden(r)).Select(r => r.Name), "list", "auto", "signin", "settings", "-me"]
                : words[1].Equals("auto", StringComparison.OrdinalIgnoreCase) ? ["on", "off", "list"] : ["-me"]);
        void Offer(string name, string title, string command, Func<ActionTarget, bool> isFor) => applecat.AddAction(
            new ExtensionAction(name, title, t => _ = Commands.DoAsync(applecat.App, t.Conversation!, command)) { Place = ActionPlace.Extras, Group = "Room temperatures", IsFor = isFor });
        Offer("hear_roomtemp", "Hear your room temperatures", "/roomtemp -me", static t => t.Conversation is not null);
        Offer("tell_roomtemp", "Tell your room temperatures", "/roomtemp", static t => t.Conversation?.IsTalk == true);
        Offer("signin_roomtemp", "Sign in to Sensibo", "/roomtemp signin", static t => t.Conversation is not null);
        applecat.AddTimer(_step, () => _ = WatchAsync(applecat, format), isRepeated: true);
    }

    private string UnitOf(Room room) => _unit() is var unit && unit == "auto" ? room.Unit : unit;

    private string Degrees(Room room, double celsius) => Words.Degrees(celsius, UnitOf(room));

    private string Climate(Room room) => Degrees(room, room.Temperature) + (room.Humidity is { } humidity ? $" with {Words.Percent(humidity)} humidity" : "");

    private bool IsHidden(Room room) => _hidden().Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Contains(room.Name, StringComparer.OrdinalIgnoreCase);

    /// <summary>The rooms that are told about now: those that the user doesn't keep to themselves, with a reading that still counts.</summary>
    private IEnumerable<Room> Told(DateTimeOffset now) => _known.Where(r => r.IsNow(now) && !IsHidden(r) && (_chosen.Value is not { } chosen || r.Id == chosen));

    private Extremes? Today(Extension applecat, Room room) =>
        _today.GetValueOrDefault(room.Id) is { } it && it.Day == DateOnly.FromDateTime(applecat.App.Clock.GetLocalNow().DateTime) ? it : null;

    private static bool HasToday(string format) => format.Contains("roomtoday", StringComparison.OrdinalIgnoreCase);

    /// <summary>Asks for the lowest and highest of today in the rooms that are told about, unless it did lately. Returns what went wrong. The rooms are told without it then.</summary>
    private async Task<string?> ReadTodayAsync(Extension applecat)
    {
        var key = _keyOfKnown;
        foreach (var room in Told(applecat.App.Clock.GetUtcNow()).ToList())
        {
            if (Today(applecat, room) is { } known && applecat.App.Clock.GetUtcNow() - known.At < _readEvery)
            {
                continue;
            }

            var (today, problem) = await _sensibo.AskTodayAsync(room.Id, key, applecat.App.Clock);
            if (key != _keyOfKnown)
            {
                return null;
            }

            if (problem is not null)
            {
                _todayFailedAt = applecat.App.Clock.GetUtcNow();
                return problem;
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
        var key = _key().Trim();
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
            if (rooms is not null)
            {
                (_known, _readAt) = (rooms, applecat.App.Clock.GetUtcNow());
            }

            return problem;
        }
    }

    private static bool Answer(CommandCall c, string text, bool isDone)
    {
        c.App.Announcer.Answer(text);
        return isDone;
    }

    private async Task<bool> RunAsync(CommandCall c, Extension applecat, Func<string> format)
    {
        var words = c.Rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var isOnlyMe = words.Contains("-me", StringComparer.OrdinalIgnoreCase);
        var rest = string.Join(' ', words.Where(w => !w.Equals("-me", StringComparison.OrdinalIgnoreCase)));
        switch (rest.ToLowerInvariant())
        {
            case "settings":
                applecat.OpenSettings();
                return true;
            case "signin":
                return await SignInAsync(c, applecat);
            case "auto list":
                var on = applecat.App.Conversations.Where(w => w.IsTalk && _isAnnounced(w) == "on").ToList();
                on.ForEach(w => c.Show(NameOf(w)));
                return Answer(c, on.Count switch { 0 => "Your room temperatures are announced nowhere", 1 => "Your room temperatures are announced in 1 place", var count => $"Your room temperatures are announced in {count} places" }, true);
            case "auto" or "auto on" or "auto off":
                return Auto(c, applecat, rest.Length > 4 ? rest[5..].ToLowerInvariant() : null);
        }

        if (_key().Trim().Length == 0)
        {
            // What was typed isn't told afterwards. Getting a key takes a while, and others may be talking by then.
            return await SignInAsync(c, applecat);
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
                return Answer(c, fitting.Count == 0 ? $"You have no room {rest}. Your rooms: {Words.Join([.. _known.Select(r => r.Name)])}" : $"More than one room fits {rest}: {Words.Join([.. fitting.Select(r => r.Name)])}", false);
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
        if (HasToday(format()) && await ReadTodayAsync(applecat) is { } missing)
        {
            c.Show($"Today's lowest and highest are missing. {missing}");
        }

        // Nothing goes to the conversation when there is nothing to tell.
        return Told(c.App.Clock.GetUtcNow()).Any() ? await applecat.App.TellAsync(c.Conversation, format(), isOnlyMe)
            : Answer(c, _known.All(IsHidden) ? "All of your rooms are ones never to tell about" : "None of your controllers is connected", false);
    }

    /// <summary>
    /// Opens the page of Sensibo in the browser, and asks for the key that the user gets there. The
    /// user signs in to Sensibo in the browser alone, and nothing of that comes here.
    /// </summary>
    private async Task<bool> SignInAsync(CommandCall c, Extension applecat)
    {
        applecat.Browse(Sensibo.SignInPage);
        var answers = await applecat.AskAsync(new Question(
            "Sign in to Sensibo",
            "A page of Sensibo opens in your browser. Sign in there, add an API key and copy it. Then come back to this window and paste it. Whoever has the key can control your air conditioners, so give it to nobody.",
            [new ExtensionSetting("api_key", "API key") { Kind = ExtensionSettingKind.Secret }])
        { Yes = "Save" });
        var before = _key();
        if (answers is not [var given] || given.Trim() is not { Length: > 0 } key)
        {
            return Answer(c, before.Trim().Length == 0 ? Sensibo.NoKey : "The API key stays as it was", false);
        }

        if (applecat.Change(_apiKey, key) is { } trouble)
        {
            return Answer(c, trouble, false);
        }

        var problem = await ReadAsync(applecat, TimeSpan.Zero);
        if (problem == Sensibo.WrongKey)
        {
            // One that worked isn't lost to a slip.
            applecat.Change(_apiKey, before);
        }

        return problem is not null ? Answer(c, problem == Sensibo.WrongKey ? problem : $"The key is saved, but not tried yet. {problem}", false)
            : Answer(c, _known.Count == 0 ? "The key works, but your account has no room with a temperature" : $"The key works. Your rooms: {Words.Join([.. _known.Select(r => r.Name)])}", true);
    }

    private bool List(CommandCall c)
    {
        var now = c.App.Clock.GetUtcNow();
        foreach (var room in _known)
        {
            string[] parts = room.IsNow(now)
                ?
                [
                    Degrees(room, room.Temperature), room.Humidity is { } humidity ? $"{Words.Percent(humidity)} humidity" : "", room.FeelsLike is { } feels ? $"feels like {Degrees(room, feels)}" : "",
                    room.Conditioner is { } it ? $"air conditioning {Words.Of(it, UnitOf(room))}{(it.IsOn && it.Fan.Length > 0 ? $" with the fan on {it.Fan}" : "")}" : "",
                    room.React is { } react ? Words.Of(react, UnitOf(room)) : "", room.NeedsCleaning ? "the filter needs cleaning" : "",
                ]
                : [$"not connected, last reading {Words.Ago(now - room.At)}"];
            c.Show($"{room.Name}: {string.Join(", ", parts.Append(IsHidden(room) ? "never told" : "").Where(p => p.Length > 0))}");
        }

        return Answer(c, _known.Count == 1 ? "1 room listed" : $"{_known.Count} rooms listed", true);
    }

    // ---- Announcing it, where the user wants that.

    private static string NameOf(Conversation where) => $"{where.Network.Title}/{where.Name}";

    private bool Auto(CommandCall c, Extension applecat, string? how)
    {
        var where = c.Conversation;
        if (where.Kind is not (ConversationKind.Channel or ConversationKind.Chat))
        {
            return Answer(c, "Your room temperatures can be announced in a channel or private chat", false);
        }

        var isWanted = how is null ? _isAnnounced(where) != "on" : how == "on";
        if (isWanted && _key().Trim().Length == 0)
        {
            return Answer(c, Sensibo.NoKey, false);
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
                && (!_told.TryGetValue(NameOf(c), out var before) || now - before >= every))];
        }

        if (_isWatching || _key().Trim() is not { Length: > 0 } key)
        {
            return;
        }

        _isWatching = true;
        try
        {
            var isDue = Due().Count > 0;
            if (key != _keyOfKnown || applecat.App.Clock.GetUtcNow() - _askedAt >= (isDue ? _lately : _readEvery))
            {
                var problem = await ReadAsync(applecat, isDue ? _lately : _readEvery);

                // Someone who waits for announcements hears once why there are none.
                if (problem == Sensibo.WrongKey && isDue && _toldAbout != key)
                {
                    applecat.App.Announcer.Answer(problem);
                    _toldAbout = key;
                }
            }

            _isOurs.Value = true;
            isDue = isDue && applecat.App.Clock.GetUtcNow() - _readAt <= _lately;
            var used = new DateTimeOffset(Interlocked.Read(ref _todayUsedAt), TimeSpan.Zero);
            if (((isDue && HasToday(format())) || applecat.App.Clock.GetUtcNow() - used < _usedLately) && applecat.App.Clock.GetUtcNow() - _todayFailedAt >= _lately)
            {
                await ReadTodayAsync(applecat);
            }

            if (applecat.App.Clock.GetUtcNow() is var now && (!isDue || !Told(now).Any()))
            {
                return;
            }

            foreach (var where in Due())
            {
                _told[NameOf(where)] = now;
                _ = applecat.App.TellAsync(where, format());
            }
        }
        finally
        {
            _isWatching = false;
        }
    }
}
