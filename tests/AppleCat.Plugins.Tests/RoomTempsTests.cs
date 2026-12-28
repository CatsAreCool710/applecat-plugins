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

using System.Net;
using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Core.Tests;
using Microsoft.Extensions.Time.Testing;
using RoomTemps;
using Say = RoomTemps.Words;
using Site = RoomTemps.Sensibo;

namespace AppleCat.Plugins.Tests;

/// <summary>All of it with made-up rooms, and never a question to the real site.</summary>
public sealed class RoomTempsTests : IDisposable
{
    private const string Key = "madeUpKey1";
    private const string NoKey = "Sensibo needs an API key. /roomtemp signin takes one, and opens the page where you get it";
    private const string WrongKey = "Sensibo didn't accept the API key. /roomtemp signin takes one, and opens the page where you get it";
    private static readonly DateTimeOffset _now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-test-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static string Pod(string name, string temperature = "23.44", string more = "", int ago = 30, string unit = "C", string alive = "true", string on = "true", string mode = "cool") =>
        $$$"""{"id":"id {{{name}}}","room":{"uid":"x","name":"{{{name}}}","icon":"x"},"temperatureUnit":"{{{unit}}}","connectionStatus":{"isAlive":{{{alive}}}},"measurements":{"time":{"time":"2026-12-28T12:00:00Z","secondsAgo":{{{ago}}}},"temperature":{{{temperature}}}{{{more}}}},"acState":{"on":{{{on}}},"mode":"{{{mode}}}","targetTemperature":25,"temperatureUnit":"C"}}""";

    private static string All(params string[] pods) => $$"""{"status":"success","result":[{{string.Join(",", pods)}}]}""";

    /// <summary>Stands for the site.</summary>
    private sealed class Pretended : HttpMessageHandler
    {
        public string Body { get; set; } = All();

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public int? RetryAfter { get; set; }

        public Exception? Trouble { get; set; }

        /// <summary>It answers once this is done.</summary>
        public Task Wait { get; set; } = Task.CompletedTask;

        /// <summary>What it says to a question about the last day of a room.</summary>
        public string Day { get; set; } = "{}";

        public HttpStatusCode DayStatus { get; set; } = HttpStatusCode.OK;

        public IEnumerable<string> AskedDays => Asked.Select(a => a.Address).Where(a => a.Contains("/historicalMeasurements?days=1", StringComparison.Ordinal));

        public List<(HttpMethod Method, string Address, string Key)> Asked { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add((request.Method, request.RequestUri!.ToString(), string.Join(",", request.Headers.GetValues("X-Api-Key"))));
            await Wait;
            if (Trouble is not null)
            {
                throw Trouble;
            }

            var isDay = request.RequestUri.AbsolutePath.Contains("/pods/id", StringComparison.Ordinal);
            var answer = new HttpResponseMessage(isDay ? DayStatus : Status) { Content = new StringContent(isDay ? Day : Body) };
            if (RetryAfter is { } wait)
            {
                answer.Headers.RetryAfter = new(TimeSpan.FromSeconds(wait));
            }

            return answer;
        }
    }

    /// <summary>A program whose user gives this answer, or cancels.</summary>
    private sealed class Asked : IClientActions
    {
        public string? Answer { get; set; }

        public List<Question> Questions { get; } = [];

        public IReadOnlyList<ClientAction> Actions => [];

        public string Input { get; set; } = "";

        public string? Bind(string action, string? keys) => null;

        public Task<IReadOnlyList<string>?> AskAsync(Question question)
        {
            Questions.Add(question);
            return Task.FromResult<IReadOnlyList<string>?>(Answer is null ? null : [Answer]);
        }
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("a:on", "on in a")]
    [InlineData("a:on b:off", "on in a and off in b")]
    [InlineData("a:on b:on", "on in a and b")]
    [InlineData("a:on b:on c:on", "on in a, b and c")]
    [InlineData("a:on b:off c:on", "on in a and c, and off in b")]
    [InlineData("a:on b:off c:on d:dry", "on in a and c, off in b, and dry in d")]
    [InlineData("a:on b: c:on", "on in a and c")]
    public void Rooms_with_the_same_are_named_together(string rooms, string said) =>
        Assert.Equal(said, Say.InRooms(rooms.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(r => r.Split(':')).Select(r => (r[0], r[1]))));

    [Fact]
    public void What_isnt_known_is_left_out_and_names_cant_break_a_message()
    {
        var rooms = Site.Read(
            All(
                Pod("Lounge room", more: ",\"humidity\":51.2,\"feelsLike\":23.9"),
                Pod("Bed\\r\\nQUIT\\u0002room\\u202e", ago: 7200, unit: "F"),
                Pod("Attic", alive: "false"),
                Pod(" ", on: "false"),
                """{"id":"new","room":null,"measurements":null}""",
                """{"id":"bare","measurements":{"temperature":20}}""",
                """{"id":"hot","room":{"name":"Hot"},"measurements":{"temperature":null},"acState":{"on":true}}"""),
            _now);
        Assert.Equal(["a room", "a room", "Attic", "BedQUITroom", "Lounge room"], rooms.Select(r => r.Name));
        Assert.Equal([false, false, true], rooms.Skip(2).Select(r => r.IsNow(_now)));
        Assert.True(rooms.Single(r => r.Id == "bare") is { Conditioner: null, Humidity: null, Unit: "C" } bare && bare.IsNow(_now));
        Assert.Equal("off", Say.Of(rooms.Single(r => r.Id == "id  ").Conditioner!, "C"));
        Assert.Equal("F", rooms.Single(r => r.Name == "BedQUITroom").Unit);
    }

    [Fact]
    public void Air_conditioners_are_told_by_what_they_do()
    {
        Assert.Equal(["cooling to 25°C", "heating to 77°F", "drying", "only blowing", "on", "off"], new (string Mode, string Unit, bool IsOn)[] { ("cool", "C", true), ("heat", "F", true), ("dry", "C", true), ("fan", "C", true), ("auto", "C", true), ("cool", "C", false) }
            .Select(m => Say.Of(new Conditioner(m.IsOn, m.Mode, 25), m.Unit)));
        var room = Site.Read(All(Pod("a").Replace("\"targetTemperature\":25,\"temperatureUnit\":\"C\"", "\"targetTemperature\":77,\"temperatureUnit\":\"F\"", StringComparison.Ordinal)), _now)[0];
        Assert.Equal("cooling to 25°C", Say.Of(room.Conditioner!, "C"));
    }

    private static string Readings(params (string Time, string Value)[] all)
    {
        var each = all.Select(r => $$"""{"time":"{{r.Time}}","value":{{r.Value}} }""");
        return $$$"""{"status":"success","result":{"temperature":[{{{string.Join(",", each)}}}],"humidity":[]}}""";
    }

    [Fact]
    public void Today_begins_at_midnight_where_the_user_is()
    {
        var text = Readings(("2026-12-27T13:59:00Z", "5"), ("2026-12-27T14:01:00Z", "18.04"), ("2026-12-28T03:00:00Z", "24"), ("2026-12-28T04:00:00Z", "null"), ("no time", "99"));
        var east = TimeZoneInfo.CreateCustomTimeZone("east", TimeSpan.FromHours(10), "east", "east");
        Assert.Equal(new Extremes(new(2026, 12, 28), 18.04, 24, _now), Site.ReadToday(text, _now, east));
        Assert.Equal((24, 24), Site.ReadToday(text, _now, TimeZoneInfo.Utc) is { } utc ? (utc.Low, utc.High) : default);
        Assert.All(["{}", """{"result":[]}""", """{"result":{"temperature":{}}}""", Readings()], none => Assert.Null(Site.ReadToday(none, _now, east)));
    }

    [Fact]
    public void The_reading_of_now_counts_for_today()
    {
        var today = new Extremes(new(2026, 12, 28), 18, 24, _now);
        Assert.Equal(["a is 21°C, between 18°C and 24°C today", "a is 25°C, between 18°C and 25°C today", "a is 21°C", "a is 21°C"],
            new[] { (21, today), (25, today), (21, null), (21, today with { Low = 21.01, High = 21.02 }) }.Select(r => Say.Today("a", r.Item1, r.Item2, "C")));
    }

    [Theory]
    [InlineData("temperature", true, 20.0, 26.0, "Climate React on, below 20°C and above 26°C")]
    [InlineData("feelslike", true, 20.0, 26.0, "Climate React on, when it feels below 20°C and above 26°C")]
    [InlineData("humidity", true, null, 60.0, "Climate React on, above 60% humidity")]
    [InlineData("temperature", true, null, null, "Climate React on")]
    [InlineData("temperature", false, 20.0, 26.0, "Climate React off")]
    public void Climate_React_is_told_with_its_limits(string measures, bool isOn, double? low, double? high, string said) =>
        Assert.Equal(said, Say.Of(new ClimateReact(isOn, measures, low, high), "C"));

    /// <summary>A program with the plugin and a key, in #a.</summary>
    private async Task WithRoomsAsync(Pretended site, Func<TestApp, Conversation, FakeTimeProvider, Task> run)
    {
        var clock = new FakeTimeProvider(_now);
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config("#a"), clock: clock, folder: Path.Combine(_folder, "data"), web: site) { Server = server };
        var it = PluginTests.Install(t, typeof(RoomTempsPlugin), _folder);
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :me ann", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a") is { IsIn: true }, "the channel");
        t.App.Current = t.Conversation("#a");
        Assert.Null(it.Change(it.OwnSettings.Single(s => s.Name == "api_key"), Key));
        await run(t, t.App.Current, clock);
    }

    private static async Task Pass(TestApp t, FakeTimeProvider clock, double minutes, double step = 1)
    {
        for (var end = clock.GetUtcNow() + TimeSpan.FromMinutes(minutes); clock.GetUtcNow() < end;)
        {
            clock.Advance(TimeSpan.FromMinutes(step));
            t.App.Tick();
            await Task.Delay(5);
        }
    }

    [Fact]
    public void The_lowest_and_highest_are_asked_for_only_where_they_are_told() => OneThread.Run(async () =>
    {
        var site = new Pretended { Body = All(Pod("Office", "21"), Pod("Lounge room", "24")), Day = Readings(("2026-12-28T03:00:00Z", "18"), ("2026-12-28T09:00:00Z", "23")) };
        await WithRoomsAsync(site, async (t, channel, clock) =>
        {
            Task<bool> Type(string text) => Commands.TypedAsync(t.App, channel, text);
            int Shown(string text) => channel.Lines.Count(l => l.Text == text);
            Assert.True(await Type("/roomtemp -me"));
            await Pass(t, clock, 40);
            Assert.Empty(site.AskedDays);

            // One room, and never one that is kept private.
            Assert.True(await Type("/set RoomTemps.format /me has room temperatures: $today"));
            Assert.True(await Type("/roomtemp office -me"));
            Assert.Equal("! me has room temperatures: Office is 21°C, between 18°C and 23°C today", t.Listener.Said[^1]);
            Assert.Contains("Office", Assert.Single(site.AskedDays), StringComparison.Ordinal);
            Assert.True(await Type("/set RoomTemps.hidden Office"));
            Assert.True(await Type("/roomtemp -me"));
            Assert.Equal("! me has room temperatures: Lounge room is 24°C, between 18°C and 24°C today", t.Listener.Said[^1]);
            Assert.Equal(2, site.AskedDays.Count());
            Assert.True(await Type("/set RoomTemps.hidden none"));

            // What is known is used again, and nobody asked for more meanwhile.
            Assert.True(await Type("/roomtemp -me"));
            Assert.Equal("! me has room temperatures: Lounge room is 24°C, between 18°C and 24°C today; Office is 21°C, between 18°C and 23°C today", t.Listener.Said[^1]);
            await Pass(t, clock, 40);
            Assert.Equal(2, site.AskedDays.Count());

            // Without them the temperatures are told all the same, and the user hears why.
            site.DayStatus = HttpStatusCode.InternalServerError;
            await Pass(t, clock, 60 * 13, step: 15);
            Assert.True(await Type("/roomtemp -me"));
            Assert.Equal("! me has room temperatures: Lounge room is 24°C; Office is 21°C", t.Listener.Said[^1]);
            Assert.Equal(1, Shown("Today's lowest and highest are missing. Sensibo couldn't tell the temperatures. Its answer was 500"));

            // It is another day by now, and the first reading of it is all there is.
            (site.DayStatus, var before) = (HttpStatusCode.OK, site.AskedDays.Count());
            Assert.True(await Type("/roomtemp -me"));
            Assert.Equal("! me has room temperatures: Lounge room is 24°C; Office is 21°C", t.Listener.Said[^1]);
            Assert.Equal(before + 2, site.AskedDays.Count());

            // A message that has it gets it, and an hour later it isn't asked for any more.
            site.Day = Readings(("2026-12-29T00:30:00Z", "19"));
            before = site.AskedDays.Count();
            await Pass(t, clock, 20);
            Assert.Equal(before, site.AskedDays.Count());
            Assert.Equal("Lounge room is 24°C; Office is 21°C", Variables.Fill("$roomtemp.today", t.Network));
            await Pass(t, clock, 2);
            Assert.Equal(before + 2, site.AskedDays.Count());
            Assert.Equal("Lounge room is 24°C, between 19°C and 24°C today; Office is 21°C, between 19°C and 21°C today", Variables.Fill("$roomtemp.today", t.Network));
            await Pass(t, clock, 75);
            before = site.AskedDays.Count();
            Assert.InRange(before, 6, 16);
            await Pass(t, clock, 60);
            Assert.Equal(before, site.AskedDays.Count());

            // So do your own words for each room.
            Assert.True(await Type("/set RoomTemps.room_format $room $temp[ ($low to $high)]"));
            Assert.True(await Type("/set RoomTemps.format /me has $rooms"));
            Assert.True(await Type("/roomtemp -me"));
            Assert.Equal(before + 2, site.AskedDays.Count());
            Assert.Equal("! me has Lounge room 24°C (19°C to 24°C) and Office 21°C (19°C to 21°C)", t.Listener.Said[^1]);
            Assert.True(await Type("/set RoomTemps.format /me has room temperatures: $today"));

            // An announcement has it too.
            Assert.True(await Type("/roomtemp auto on"));
            await Pass(t, clock, 7);
            await t.Until(() => channel.Lines.Any(l => l.Kind == LineKind.Action), "the announcement");
            Assert.EndsWith("Office is 21°C, between 19°C and 21°C today", channel.Lines.Last(l => l.Kind == LineKind.Action).Text, StringComparison.Ordinal);
            Assert.All(site.Asked, a => Assert.Equal((HttpMethod.Get, Key), (a.Method, a.Key)));
        });
    });

    [Fact]
    public void Rooms_with_commas_in_their_names_can_be_kept_private() => OneThread.Run(async () =>
    {
        var site = new Pretended { Body = All(Pod("Office, upstairs", "21"), Pod("Upstairs", "20"), Pod("Lounge room", "24")) };
        await WithRoomsAsync(site, async (t, channel, _) =>
        {
            Task<bool> Type(string text) => Commands.TypedAsync(t.App, channel, text);
            Assert.True(await Type("/set RoomTemps.hidden shed, Office, upstairs, garage"));
            Assert.True(await Type("/roomtemp ,-me"));
            Assert.Equal("! me has 24°C in Lounge room", t.Listener.Said[^1]);
            Assert.True(await Type("/roomtemp list"));
            Assert.Contains(channel.Lines, l => l.Text == "Office, upstairs: 21°C, air conditioning cooling to 25°C, never told");
            Assert.Contains(channel.Lines, l => l.Text == "Among the rooms never to tell about, shed and garage are no room of yours");
            Assert.True(await Type("/set RoomTemps.hidden Office"));
            Assert.True(await Type("/roomtemp office,\t-ME"));
            Assert.Equal("! me has 21°C in Office, upstairs", t.Listener.Said[^1]);
            Assert.True(await Type("/roomtemp auto on"));
            Assert.Contains(channel.Lines, l => l.Text == "Among the rooms never to tell about, Office is no room of yours");
            Assert.DoesNotContain(channel.Lines, l => l.Kind == LineKind.Action);
        });
    });

    [Fact]
    public void After_signing_out_nothing_is_told_any_more() => OneThread.Run(async () =>
    {
        var site = new Pretended { Body = All(Pod("Office", "21")), Day = Readings(("2026-12-28T03:00:00Z", "18")) };
        await WithRoomsAsync(site, async (t, channel, clock) =>
        {
            Task<bool> Type(string text) => Commands.TypedAsync(t.App, channel, text);
            Assert.True(await Type("/roomtemp -me"));
            Assert.Equal("21°C in Office", Variables.Fill("$roomtemp.temps", t.Network));
            Assert.True(await Type("/set RoomTemps.format $today"));

            // Once while the rooms are asked for, and once while the last day of one is.
            foreach (var minutes in new[] { 2, 0 })
            {
                clock.Advance(TimeSpan.FromMinutes(minutes));
                var wait = new TaskCompletionSource();
                site.Wait = wait.Task;
                var before = site.Asked.Count;
                var asking = Type("/roomtemp");
                await t.Until(() => site.Asked.Count > before, "the question");
                Assert.True(await Type("/roomtemp signout"));
                Assert.Equal("", Variables.Fill("$roomtemp.temps$roomtemp.names", t.Network));
                wait.SetResult();
                Assert.False(await asking);
                Assert.Equal("! " + NoKey, t.Listener.Said[^1]);
                Assert.Equal(before + 1, site.Asked.Count);
                Assert.Equal("", Variables.Fill("$roomtemp.temps", t.Network));
                Assert.True(await Type("/set RoomTemps.api_key " + Key));
                Assert.True(await Type("/set RoomTemps.format $temps"));
                Assert.True(await Type("/roomtemp -me"));
                Assert.True(await Type("/set RoomTemps.format $today"));
            }

            Assert.DoesNotContain(channel.Lines, l => l.Text.Contains("Office is", StringComparison.Ordinal));
        });
    });

    /// <summary>The words for each room are about the network that gets them.</summary>
    [Fact]
    public void Each_network_gets_its_own_nick() => OneThread.Run(async () =>
    {
        var site = new Pretended { Body = All(Pod("Office", "21")) };
        await WithRoomsAsync(site, async (t, channel, _) =>
        {
            Task<bool> Type(string text) => Commands.TypedAsync(t.App, channel, text);
            t.App.Networks[0].Config.RealName = "First";
            var other = t.App.AddNetwork(new NetworkConfig { Name = "Other", Host = "irc.test", Nick = "me", RealName = "Second" });
            Assert.True(await Type("/set RoomTemps.format $rooms"));
            Assert.True(await Type("/set RoomTemps.room_format $Y in $network: $temp"));
            Assert.True(await Commands.TypedAsync(t.App, other.Server, "/roomtemp -me"));
            Assert.Equal("! Second in Other: 21°C", t.Listener.Said[^1]);
            Assert.True(await Type("/roomtemp -me"));
            Assert.Equal("! First in Net: 21°C", t.Listener.Said[^1]);
            Assert.Equal("", Variables.Fill("$roomtemp.rooms", other));
            Assert.True(await Type("/set RoomTemps.room_format $room $temp"));
            Assert.Equal("Office 21°C", Variables.Fill("$roomtemp.rooms", other));
        });
    });

    [Fact]
    public void After_trouble_the_site_has_a_rest() => OneThread.Run(async () =>
    {
        var site = new Pretended { Trouble = new HttpRequestException("no") };
        await WithRoomsAsync(site, async (t, channel, clock) =>
        {
            Assert.True(await Commands.TypedAsync(t.App, channel, "/set RoomTemps.statusbar on"));
            await Pass(t, clock, 30);
            Assert.InRange(site.Asked.Count, 4, 8);

            // It goes on by itself.
            (site.Trouble, site.Body) = (null, All(Pod("Office", "21")));
            await Pass(t, clock, 7);
            Assert.Equal("21°C in Office", Assert.Single(t.App.Extensions.StatusTexts));
        });
    });

    [Fact]
    public void The_list_has_what_only_the_user_wants_to_know() => OneThread.Run(async () =>
    {
        var more = Pod("Office", "21").Replace("\"mode\":", "\"fanLevel\":\"medium_low\",\"mode\":", StringComparison.Ordinal);
        more = more[..^1] + ""","smartMode":{"enabled":true,"type":"temperature","lowTemperatureThreshold":20,"highTemperatureThreshold":26.5},"filtersCleaning":{"shouldCleanFilters":true}}""";
        var site = new Pretended { Body = All(more, Pod("Shed", on: "false")[..^1] + ""","smartMode":null,"filtersCleaning":{"shouldCleanFilters":false}}""") };
        await WithRoomsAsync(site, async (t, channel, _) =>
        {
            Assert.True(await Commands.TypedAsync(t.App, channel, "/roomtemp list"));
            Assert.Contains(channel.Lines, l => l.Text == "Office: 21°C, air conditioning cooling to 25°C with the fan on medium low, Climate React on, below 20°C and above 26.5°C, the filter needs cleaning");
            Assert.Contains(channel.Lines, l => l.Text == "Shed: 23.4°C, air conditioning off");
            Assert.Empty(site.AskedDays);
        });
    });

    /// <summary>All of it against a server that is part of the test.</summary>
    [Fact]
    public void It_is_told_when_asked_and_announced_only_where_wanted() => OneThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(_now);
        var site = new Pretended { Body = All(Pod("Lounge room", more: ",\"humidity\":51.2,\"feelsLike\":23.9"), Pod("Bedroom", "21", on: "false"), Pod("Bedroom 2", "19", ago: 7200)) };
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config("#a", "#b"), clock: clock, folder: Path.Combine(_folder, "data"), web: site) { Server = server };
        var it = PluginTests.Install(t, typeof(RoomTempsPlugin), _folder);

        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :me ann", ":s 366 me #a :End", ":me!u@h JOIN #b", ":s 353 me = #b :me ann", ":s 366 me #b :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a") is { IsIn: true } && t.Network.Find("#b") is { IsIn: true }, "the channels");
        var channel = t.Conversation("#a");
        t.App.Current = channel;
        Task<bool> Type(string text) => Commands.TypedAsync(t.App, channel, text);
        int Sent() => t.App.Conversations.Sum(c => c.Lines.Count(l => l.Kind == LineKind.Action));
        async Task Pass(double minutes)
        {
            for (var end = clock.GetUtcNow() + TimeSpan.FromMinutes(minutes); clock.GetUtcNow() < end;)
            {
                clock.Advance(TimeSpan.FromMinutes(1));
                t.App.Tick();
                await Task.Delay(5);
            }
        }

        async Task Refused(string text, string why)
        {
            Assert.False(await Type(text));
            Assert.Equal("! " + why, t.Listener.Said[^1]);
        }

        // Without a key nothing is asked, and nothing sent.
        await Pass(20);
        await Refused("/roomtemp", NoKey);
        await Refused("/roomtemp auto on", NoKey);
        Assert.Empty(site.Asked);

        // Signing in opens the page to get one, and asks for it. It is wrong, then right, and canceling keeps it.
        var client = new Asked();
        var pages = new List<string>();
        t.App.Client = client;
        t.App.WindowAsked += (request, _, text) => pages.Add(request == WindowRequest.Browse ? text : request.ToString());
        await Refused("/roomtemp", NoKey);
        Assert.Empty(pages);
        client.Answer = "  ";
        await Refused("/roomtemp signin", "There is no API key yet. You can also type it after /roomtemp signin");
        Assert.Equal(["https://home.sensibo.com/me/api"], pages);
        Assert.Equal(ExtensionSettingKind.Secret, Assert.Single(Assert.Single(client.Questions).Fields).Kind);
        Assert.Empty(site.Asked);
        (client.Answer, site.Status) = ("wrongKey0", HttpStatusCode.Forbidden);
        await Refused("/roomtemp signin", "Sensibo didn't accept that API key");
        Assert.Equal("wrongKey0", Assert.Single(site.Asked).Key);
        await Refused("/roomtemp", NoKey);
        site.Trouble = new HttpRequestException("no");
        client.Answer = $" {Key} ";
        Assert.True(await Type("/roomtemp signin"));
        Assert.Equal("! The API key is saved, but couldn't be tried. Sensibo can't be reached", t.Listener.Said[^1]);
        (site.Trouble, site.Status) = (null, HttpStatusCode.OK);
        Assert.True(await Type("/roomtemp signin"));
        Assert.Equal("! The API key works and is saved. Your rooms: Bedroom, Bedroom 2 and Lounge room", t.Listener.Said[^1]);
        (client.Answer, site.Status) = ("wrongKey0", HttpStatusCode.Forbidden);
        await Refused("/roomtemp signin", "Sensibo didn't accept that API key, so the one before stays");
        client.Answer = null;
        await Refused("/roomtemp signin", "The API key stays as it was");
        site.Status = HttpStatusCode.OK;
        Assert.True(await Type("/roomtemp -me"));
        Assert.Equal(Key, site.Asked[^1].Key);
        Assert.Equal(0, Sent());
        Assert.DoesNotContain(t.App.Conversations.SelectMany(c => c.Lines), l => l.Text.Contains(Key, StringComparison.Ordinal));
        Assert.All(pages, p => Assert.Equal("https://home.sensibo.com/me/api", p));
        site.Asked.Clear();
        Assert.All(it.OwnSettings, s => Assert.Null(it.WhyNot(s, s.Usual)));
        var key = it.OwnSettings.Single(s => s.Name == "api_key");
        Assert.Null(it.Change(key, "with space"));
        await Refused("/roomtemp", WrongKey);
        Assert.Empty(site.Asked);

        // The key is in no address, and only reading is asked for.
        Assert.Null(it.Change(key, Key));
        Assert.True(await Type("/roomtemp -me"));
        Assert.Equal("! me has 21°C in Bedroom and 23.4°C in Lounge room", t.Listener.Said[^1]);
        var asked = Assert.Single(site.Asked);
        Assert.Equal((HttpMethod.Get, Key), (asked.Method, asked.Key));
        Assert.StartsWith("https://home.sensibo.com/", asked.Address, StringComparison.Ordinal);
        Assert.DoesNotContain(Key, asked.Address, StringComparison.Ordinal);
        Assert.DoesNotContain("location", asked.Address, StringComparison.Ordinal);

        // One room, by its name or a part of it. Asking again at once doesn't ask the site.
        Assert.True(await Type("/roomtemp lounge -me"));
        Assert.Equal("! me has 23.4°C in Lounge room", t.Listener.Said[^1]);
        Assert.True(await Type("/roomtemp BEDROOM -me"));
        Assert.Equal("! me has 21°C in Bedroom", t.Listener.Said[^1]);
        await Refused("/roomtemp room", "More than one room fits room: Bedroom, Bedroom 2 and Lounge room");
        await Refused("/roomtemp attic", "You have no room attic. Your rooms: Bedroom, Bedroom 2 and Lounge room");
        await Refused("/roomtemp bedroom 2", "The controller in Bedroom 2 isn't connected");
        Assert.True(await Type("/roomtemp list"));
        Assert.Equal("! 3 rooms listed", t.Listener.Said[^1]);
        Assert.Contains(channel.Lines, l => l.Text == "Lounge room: 23.4°C, 51% humidity, feels like 23.9°C, air conditioning cooling to 25°C");
        Assert.Contains(channel.Lines, l => l.Text == "Bedroom 2: not connected, last reading 2 hours ago");
        Assert.Single(site.Asked);
        Assert.Equal(
            "51% in Lounge room | 21°C in Bedroom and 23.4°C with 51% humidity in Lounge room | 23.9°C in Lounge room | off in Bedroom and cooling to 25°C in Lounge room",
            Variables.Fill("$roomtemp.humidities | $roomtemp.climates | $roomtemp.feels | $roomtemp.acs", t.Network));

        Assert.Equal(
            "2: Bedroom and Lounge room, 22.2°C from 21°C in Bedroom to 23.4°C in Lounge room. Bedroom 21°C off.",
            Variables.Fill("$roomtemp.count: $roomtemp.names, $roomtemp.average from $roomtemp.coldest to $roomtemp.warmest. $roomtemp.room $roomtemp.temp $roomtemp.mode$roomtemp.target.", t.Network));

        // Every format can be the user's own, also that of each room.
        Assert.True(await Type("/set RoomTemps.format /me has $rooms on $network"));
        Assert.True(await Type("/roomtemp -me"));
        Assert.Equal("! me has 21°C in Bedroom and 23.4°C in Lounge room on Net", t.Listener.Said[^1]);
        Assert.True(await Type("/set RoomTemps.room_format $room $temp[ at $humidity][, set to $target][ $rooms]"));
        Assert.True(await Type("/set RoomTemps.between |"));
        Assert.True(await Type("/roomtemp -me"));
        Assert.Equal("! me has Bedroom 21°C | Lounge room 23.4°C at 51%, set to 25°C on Net", t.Listener.Said[^1]);
        Assert.True(await Type("/roomtemp lounge -me"));
        Assert.Equal("! me has Lounge room 23.4°C at 51%, set to 25°C on Net", t.Listener.Said[^1]);
        Assert.True(await Type("/set -default RoomTemps.format"));
        var names = it.Variables.Select(v => v.Name).ToHashSet();
        Assert.All(it.OwnSettings.SelectMany(s => s.Presets), p => Assert.All(System.Text.RegularExpressions.Regex.Matches(p.Value, @"\$([a-z]+)"), m => Assert.Contains(m.Groups[1].Value, names)));

        // The unit, and rooms that stay private.
        Assert.True(await Type("/set RoomTemps.unit F"));
        Assert.True(await Type("/set RoomTemps.hidden attic, bedroom"));
        Assert.True(await Type("/roomtemp -me"));
        Assert.Equal("! me has 74.2°F in Lounge room", t.Listener.Said[^1]);
        await Refused("/roomtemp bedroom", "Bedroom is one of the rooms never to tell about. /roomtemp list shows it to you alone");
        Assert.True(await Type("/roomtemp list"));
        Assert.Contains(channel.Lines, l => l.Text == "Bedroom: 69.8°F, air conditioning off, never told");
        Assert.True(await Type("/set RoomTemps.unit auto"));

        // Two that cool to the same are told as one, in one room or all.
        Assert.True(await Type("/set RoomTemps.hidden attic"));
        await Pass(2);
        site.Body = All(Pod("Lounge room", "24"), Pod("Bedroom", "21"), Pod("Office", "21", on: "false"));
        Assert.True(await Type("/set RoomTemps.format /me has $temps[, and the air conditioning is $acs]"));
        Assert.True(await Type("/roomtemp -me"));
        Assert.Equal("! me has 21°C in Bedroom and Office, and 24°C in Lounge room, and the air conditioning is cooling to 25°C in Bedroom and Lounge room, and off in Office", t.Listener.Said[^1]);
        Assert.True(await Type("/roomtemp lounge -me"));
        Assert.Equal("! me has 24°C in Lounge room, and the air conditioning is cooling to 25°C in Lounge room", t.Listener.Said[^1]);
        Assert.True(await Type("/set -default RoomTemps.format"));
        Assert.True(await Type("/set RoomTemps.hidden attic, bedroom"));

        // What goes wrong is said to the user alone.
        await Pass(2);
        site.Status = HttpStatusCode.InternalServerError;
        await Refused("/roomtemp", "Sensibo couldn't tell the temperatures. Its answer was 500");
        (site.Status, site.Body) = (HttpStatusCode.OK, "<html>");
        await Refused("/roomtemp", "Sensibo's answer wasn't understood");
        foreach (var body in new[] { "[]", "{}", """{"result":{}}""", """{"result":null}""", """{"result":[1]}""" })
        {
            site.Body = body;
            await Refused("/roomtemp", "Sensibo's answer wasn't understood");
        }

        site.Trouble = new HttpRequestException("no");
        await Refused("/roomtemp", "Sensibo can't be reached");
        (site.Trouble, site.Status, site.RetryAfter) = (null, HttpStatusCode.TooManyRequests, 100);
        await Refused("/roomtemp", "Sensibo is busy. Try again in 2 minutes");

        // It isn't asked again until then.
        (site.Status, site.RetryAfter, site.Body) = (HttpStatusCode.OK, null, All());
        var before = site.Asked.Count;
        await Refused("/roomtemp", "Sensibo is busy. Try again in 2 minutes");
        Assert.Equal(before, site.Asked.Count);
        await Pass(2);
        await Refused("/roomtemp", "Sensibo knows no room with a temperature in your account");
        Assert.Equal(0, Sent());

        // It goes to the conversation when it is asked to.
        site.Body = All(Pod("Lounge room", "24"), Pod("Bedroom", "21"));
        await Pass(2);
        Assert.True(await Type("/roomtemp"));
        Assert.Equal("PRIVMSG #a :\u0001ACTION has 24°C in Lounge room\u0001", await server.Expect("PRIVMSG"));

        // The variables stay current, without asking often.
        before = site.Asked.Count;
        site.Body = All(Pod("Lounge room", "25"));
        await Pass(60);
        Assert.Equal("25°C in Lounge room", Variables.Fill("$roomtemp.temps", t.Network));
        Assert.InRange(site.Asked.Count - before, 3, 5);
        Assert.Equal(1, Sent());

        // Once an hour where it is wanted, and nowhere else.
        Assert.True(await Type("/roomtemp auto on"));
        Assert.Equal("! Your room temperatures are announced in #a every 60 minutes", t.Listener.Said[^1]);
        Assert.True(await Type("/roomtemp auto list"));
        Assert.Equal("! Your room temperatures are announced in 1 place", t.Listener.Said[^1]);
        await Pass(6);
        await t.Until(() => Sent() == 2, "the first announcement");
        await Pass(45);
        Assert.Equal(2, Sent());
        await Pass(20);
        await t.Until(() => Sent() == 3, "the second announcement");

        // Without a new reading nothing is announced, and a refused key is told of once.
        int Refusals() => t.Listener.Said.Count(s => s == "! " + WrongKey);
        var refusals = Refusals();
        site.Status = HttpStatusCode.Unauthorized;
        await Pass(90);
        Assert.Equal(3, Sent());
        Assert.Equal(refusals + 1, Refusals());
        Assert.Equal("", Variables.Fill("$roomtemp.temps", t.Network));
        site.Status = HttpStatusCode.OK;
        await Pass(7);
        await t.Until(() => Sent() == 4, "the one after the trouble");
        Assert.True(await Type("/roomtemp auto off"));
        await Pass(70);
        Assert.Equal(4, Sent());
        Assert.True(await Type("/roomtemp signout"));
        await Refused("/roomtemp", NoKey);
        Assert.Null(it.Change(key, Key));
        Assert.DoesNotContain(t.Conversation("#b").Lines, l => l.Kind == LineKind.Action);
        Assert.All(site.Asked, a => Assert.Equal(HttpMethod.Get, a.Method));

        // Another account's rooms aren't told as this one's.
        Assert.Null(it.Change(key, "otherKey2"));
        site.Trouble = new HttpRequestException("no");
        await Refused("/roomtemp", "Sensibo can't be reached");
        Assert.Equal("", Variables.Fill("$roomtemp.temps", t.Network));
    });
}
