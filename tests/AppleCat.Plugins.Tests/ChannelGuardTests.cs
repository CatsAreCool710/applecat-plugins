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

using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Core.Tests;
using AppleCat.Irc.Protocol;
using AppleCat.Irc.Session;
using ChannelGuard;
using Microsoft.Extensions.Time.Testing;

namespace AppleCat.Plugins.Tests;

public sealed class ChannelGuardTests
{
    private static readonly Limits Usual = new(6, TimeSpan.FromSeconds(8), 3, TimeSpan.FromSeconds(60), 80, 20, ["spam", "cheap*"]);

    private static (Watch Watch, FakeTimeProvider Clock) Watching()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        return (new Watch(clock), clock);
    }

    [Fact]
    public void Floods_and_repeats_are_noticed_and_ordinary_talk_is_not()
    {
        var (watch, clock) = Watching();
        for (var i = 0; i < 30; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(2));
            Assert.Null(watch.See(new("ann"), $"message {i}", Usual));
        }

        Assert.Equal([null, null, null, null, null, "Too many messages at once"], Enumerable.Range(0, 6).Select(i => watch.See(new("bob"), $"line {i}", Usual)));
        Assert.Null(watch.See(new("eve"), "Buy this", Usual));
        clock.Advance(TimeSpan.FromSeconds(20));
        Assert.Null(watch.See(new("eve"), "buy this ", Usual));
        clock.Advance(TimeSpan.FromSeconds(20));
        Assert.Equal("Saying the same again and again", watch.See(new("eve"), "BUY THIS", Usual));
        Assert.All(Enumerable.Range(0, 50), _ => Assert.Null(watch.See(new("dan"), "same", Usual with { FloodLines = 0, RepeatTimes = 0 })));
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(1, true)]
    public void A_server_one_second_ahead_still_leaves_time_between_messages(int apart, bool flood)
    {
        var (watch, clock) = Watching();
        var limits = Usual with { FloodLines = 8 };
        for (var i = 0; i < 8; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(apart));
            var reason = watch.See(new("ann"), $"message {i}", limits, clock.GetUtcNow().AddSeconds(1));
            Assert.Equal(i == 7 && flood ? "Too many messages at once" : null, reason);
        }
    }

    [Fact]
    public void A_late_group_stays_together_when_only_the_last_time_is_ahead()
    {
        var (watch, clock) = Watching();
        var now = clock.GetUtcNow();
        for (var i = 0; i < 5; i++)
        {
            Assert.Null(watch.See(new("ann"), $"message {i}", Usual, now.AddSeconds(i - 30)));
        }

        Assert.Equal("Too many messages at once", watch.See(new("ann"), "one more", Usual, now.AddSeconds(1)));
    }

    [Fact]
    public void A_server_one_second_ahead_still_leaves_time_between_repeated_words()
    {
        var (watch, clock) = Watching();
        for (var i = 0; i < 3; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(31));
            Assert.Null(watch.See(new("ann"), "hello", Usual, clock.GetUtcNow().AddSeconds(1)));
        }
    }

    private sealed class ChangingClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void An_early_message_can_be_followed_by_a_change_of_clock()
    {
        var clock = new ChangingClock();
        var watch = new Watch(clock);
        Assert.Null(watch.See(new("ann"), "first", Usual, DateTimeOffset.MinValue.AddSeconds(1)));
        clock.Now = clock.Now.AddSeconds(-10);
        Assert.Null(watch.See(new("ann"), "second", Usual, clock.Now.AddSeconds(1)));
    }

    [Fact]
    public void Putting_the_clock_back_and_forward_leaves_no_line_in_the_future()
    {
        var clock = new ChangingClock();
        var watch = new Watch(clock);
        var limits = Usual with { FloodLines = 3 };
        foreach (var seconds in new[] { 0, -10, 10, 11, 19 })
        {
            clock.Now = DateTimeOffset.UnixEpoch.AddSeconds(seconds);
            Assert.Null(watch.See(new("ann"), $"message {seconds}", limits, seconds <= 10 ? clock.Now.AddSeconds(1) : clock.Now));
        }
    }

    [Theory]
    [InlineData("WHY DOES NOBODY EVER ANSWER ME", "Writing in capitals")]
    [InlineData("LOL OK", null)]
    [InlineData("NASA and ESA are launching a new telescope", null)]
    [InlineData("\u732B\u304C\u597D\u304D\u3067\u3059\u732B\u304C\u597D\u304D\u3067\u3059\u732B\u304C\u597D\u304D\u3067\u3059", null)]
    [InlineData("no Spam, please", "Words that aren't wanted here")]
    [InlineData("a spammer", null)]
    [InlineData("the cheapest ones", "Words that aren't wanted here")]
    [InlineData("a uncheap one", null)]
    public void Capitals_and_unwanted_words_are_noticed(string text, string? reason) => Assert.Equal(reason, Watching().Watch.See(new("ann"), text, Usual));

    [Fact]
    public void Offences_add_up_until_they_are_long_ago_and_lines_on_their_way_do_not_count()
    {
        var (watch, clock) = Watching();
        Assert.Equal(1, watch.Offend(new("ann"), TimeSpan.FromMinutes(10)));
        Assert.Null(watch.See(new("ann"), "spam", Usual));
        clock.Advance(Watch.Grace);
        Assert.NotNull(watch.See(new("ann"), "spam", Usual));
        Assert.Equal(2, watch.Offend(new("ann"), TimeSpan.FromMinutes(10)));
        clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(1, watch.Offend(new("ann"), TimeSpan.FromMinutes(10)));
    }

    /// <summary>Whoever comes from the same address later isn't told off for what someone with another account did.</summary>
    [Fact]
    public void Offences_belong_to_one_person()
    {
        var (watch, _) = Watching();
        int Offend(string nick, string address, string? account = null, bool isAlone = true) => watch.Offend(new(nick, address, account, isAlone), TimeSpan.FromMinutes(10));
        Assert.Equal(1, Offend("ann", "u@h", "annsaccount"));
        Assert.Equal(1, Offend("bob", "u@h", "bobsaccount"));
        Assert.Equal(2, Offend("ann2", "x@elsewhere", "AnnsAccount"));

        // With no account it takes both the address and the nick to recognize someone.
        Assert.Equal(1, Offend("dan", "d@h2"));
        watch.Left(new("dan", "d@h2", IsAlone: true));
        watch.Came(new("dan2", "d@h2", IsAlone: true));
        Assert.Equal(1, Offend("dan2", "d@h2"));
        watch.Came(new("dan", "d@h2", IsAlone: true));
        Assert.Equal(2, Offend("dan", "d@h2"));
        Assert.Equal(1, Offend("eve", "d@h2", isAlone: false));
        watch.Rename("eve", "fay");
        Assert.Equal(2, Offend("fay", "d@h2", isAlone: false));

        // Logging in changes nothing either.
        Assert.Equal(3, Offend("fay", "d@h2", "fays", isAlone: false));
    }

    /// <summary>Once two people were there from one address at the same time, neither is ever taken for the other, however they come and go.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void People_who_share_an_address_are_never_taken_for_each_other(bool isKnown, bool comesBack)
    {
        var (watch, _) = Watching();

        // The address of someone who says nothing can be unknown.
        foreach (var i in Enumerable.Range(0, 5))
        {
            Assert.Null(watch.See(new("ann", "guest@web", IsAlone: !isKnown), $"line {i}", Usual));
        }

        watch.Left(new("ann", "guest@web", IsAlone: !isKnown));
        if (comesBack)
        {
            watch.Left(new("bob", "guest@web", IsAlone: true));
            watch.Came(new("bob", "guest@web", IsAlone: true));
        }

        Assert.Null(watch.See(new("bob", "guest@web", IsAlone: true), "hello", Usual));
        Assert.Equal(1, watch.Offend(new("bob", "guest@web", IsAlone: true), TimeSpan.FromMinutes(10)));

        // Someone who comes while the other is there is another person too.
        watch.Offend(new("dan", "guest@other", IsAlone: true), TimeSpan.FromMinutes(10));
        watch.Came(new("eve", "guest@other", IsAlone: false));
        watch.Left(new("dan", "guest@other", IsAlone: false));
        Assert.Equal(1, watch.Offend(new("eve", "guest@other", IsAlone: true), TimeSpan.FromMinutes(10)));
        watch.Left(new("eve", "guest@other", IsAlone: true));
        watch.Came(new("eve", "guest@other", IsAlone: true));
        Assert.Equal(2, watch.Offend(new("eve", "guest@other", IsAlone: true), TimeSpan.FromMinutes(10)));
    }

    [Fact]
    public void Only_what_a_rule_needs_is_remembered()
    {
        var (watch, clock) = Watching();
        for (var i = 0; i < 500; i++)
        {
            watch.See(new("ann"), $"line {i}", Usual with { FloodLines = 0, RepeatTimes = 100 });
        }

        Assert.Equal((1, 100), watch.Size);
        var none = Usual with { FloodLines = 0, RepeatTimes = 0 };
        Assert.Null(watch.See(new("ann"), "hello", none));
        Assert.Equal((1, 0), watch.Size);
        Assert.Null(watch.See(new("bob"), "hello", Usual));
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Null(watch.See(new("eve"), "hello", Usual));
        Assert.Equal((1, 1), watch.Size);
    }

    [Theory]
    [InlineData("annsaccount", true)]
    [InlineData("ann", false)]
    [InlineData("*!*@home.example.org", true)]
    [InlineData("*@*.example.org", true)]
    [InlineData("*!*@example.net", false)]
    public void People_are_known_by_account_or_host_and_never_by_nick(string entry, bool isKnown)
    {
        Assert.Null(People.WhyNot(entry));
        Assert.Equal(isKnown, People.Has("other\n" + entry, new UserInfo("ann", "u", "home.example.org", "AnnsAccount"), CaseMapping.Rfc1459));
    }

    [Theory]
    [InlineData("ann!*@*")]
    [InlineData("ann*")]
    [InlineData("*!*@*.*")]
    public void Masks_that_fit_anyone_with_the_nick_are_refused(string entry)
    {
        Assert.NotNull(People.WhyNot(entry));
        Assert.False(People.Has(entry, new UserInfo("ann", "u", "home.example.org"), CaseMapping.Rfc1459));
    }

    /// <summary>All of it against a server, in one channel where we are an operator.</summary>
    [Fact]
    public void A_channel_is_looked_after() => OneThread.Run(async () =>
    {
        using var folder = new Folder();
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config("#a"), clock: null, folder: Path.Combine(folder.Path, "data")) { Server = server };
        var it = PluginTests.Install(t, typeof(ChannelGuardPlugin), folder.Path);
        var connecting = t.Network.ConnectAsync();
        await server.Accept("extended-join account-notify");
        await server.Expect("JOIN #a");
        await server.Send(":me!u@h JOIN #a * :Me", ":s 353 me = #a :@me +vic bob", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a") is { IsOperator: true }, "the channel");
        var channel = t.Conversation("#a");
        t.App.Current = channel;
        Task<bool> Type(string text) => Commands.TypedAsync(t.App, channel, text);

        // Op by account, after a moment, and not for the nick alone.
        Assert.True(await Asking(server, Type("/autoop add annsaccount"), "annsaccount", ":s 401 me annsaccount :No such nick"));
        Assert.False(await Type("/autoop add ann!*@*"));
        Assert.False(await Asking(server, Type("/autoop add bob"), "bob", ":s 311 me bob u host3 * :Bob"));
        Assert.Contains("isn't logged in", t.Listener.Said[^1], StringComparison.Ordinal);
        await server.Send(":ann!u@host1 JOIN #a annsaccount :Ann", ":annsaccount!u@host2 JOIN #a * :Not Ann");
        await Ticking(t, server.Expect("WHOIS annsaccount"));
        await server.Send(":s 311 me annsaccount u host2 * :Not Ann", ":s 318 me annsaccount :End");
        Assert.Equal("MODE #a +o ann", await Ticking(t, server.Expect("MODE #a +o")));
        await server.Send(":me!u@h MODE #a +o ann");

        // The modes go back.
        Assert.False(await Type("/modelock nt"));
        Assert.True(await Type("/modelock +nt-s"));
        await Ticking(t, server.Expect("MODE #a"));
        await server.Send(":s 324 me #a +nt");
        await t.Until(() => channel.KnowsModes, "the modes");
        await server.Send(":ann!u@host1 MODE #a -t+s");
        Assert.Equal("MODE #a +t-s", await Ticking(t, server.Expect("MODE #a +t")));
        await server.Send(":me!u@h MODE #a +t-s");

        // First told, then kicked, then banned for a while. People with voice are left alone.
        Assert.True(await Type("/protect on"));
        Assert.True(await Type("/set ChannelGuard.words spam"));
        await server.Send(":vic!u@host4 PRIVMSG #a :spam", ":bob!u@host3 PRIVMSG #a :spam");
        Assert.StartsWith("NOTICE bob :#a: Words that aren't wanted here", await Ticking(t, server.Expect("NOTICE")), StringComparison.Ordinal);
        Assert.Contains(channel.Lines, l => l.Text == "Warned bob: Words that aren't wanted here");
        await Task.Delay(Watch.Grace + TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken);
        await server.Send(":bob!u@host3 PRIVMSG #a :more spam");
        Assert.Equal("KICK #a bob :Words that aren't wanted here", await Ticking(t, server.Expect("KICK")));

        // Clones, when they join and when asked.
        await server.Send(":bob2!x@host3 JOIN #a * :Bob");
        Assert.True(await Type("/set ChannelGuard.clone_notice on"));
        await server.Send(":bob3!x@host3 JOIN #a * :Bob");
        await t.Until(() =>
        {
            t.App.Tick();
            return channel.Lines.Any(l => l.Text.Contains("bob3", StringComparison.Ordinal) && l.Text.Contains("the same address", StringComparison.Ordinal));
        }, "the clones", 15);
        Assert.True(await Type("/clones"));
        Assert.Contains("have the same address", t.Listener.Said[^1], StringComparison.Ordinal);
        var count = channel.Lines.Count;
        Assert.False(await Type("/clones -all"));
        Assert.Contains("-all", t.Listener.Said[^1], StringComparison.Ordinal);
        Assert.Contains("/find_clones", t.Listener.Said[^1], StringComparison.Ordinal);
        Assert.Contains("/user_clones -all", t.Listener.Said[^1], StringComparison.Ordinal);
        Assert.DoesNotContain(channel.Lines.Skip(count), l => l.Text.Contains("host3", StringComparison.Ordinal));
        Assert.False(await Type("/find_clones ann"));
        Assert.Contains("ann", t.Listener.Said[^1], StringComparison.Ordinal);
        Assert.False(await Commands.TypedAsync(t.App, t.Network.Server, "/clones"));

        // Another one with the same command, which was loaded first, changes nothing in the menu, and there is a name that only this one has.
        t.App.Extensions.Unload(it);
        Assert.Null(t.App.Extensions.Save("other", "applecat.command('clones', () => 'other');") ?? t.App.Extensions.Load("other", isPlugin: false));
        Assert.Null(t.App.Extensions.Load("ChannelGuard", isPlugin: true));
        Assert.False(await Type("/clones"));
        Assert.EndsWith("other", t.Listener.Said[^1], StringComparison.Ordinal);
        var target = new ActionTarget(channel);
        foreach (var find in new Func<Task>[]
        {
            () => Type("/find_clones"),
            () =>
            {
                t.App.Extensions.ActionsFor(ActionPlace.Conversation, target).Single(a => a.Name == "clones").RunOn!(target);
                return Task.CompletedTask;
            },
        })
        {
            t.Listener.Take();
            await find();
            Assert.Contains("have the same address", t.Listener.Said[^1], StringComparison.Ordinal);
        }
    });

    [Theory]
    [InlineData(false, "kick", false, false, null)]
    [InlineData(true, "kick", false, false, null)]
    [InlineData(false, "ban", false, false, "*!*@web")]
    [InlineData(true, "ban", false, false, "*!*@web")]
    [InlineData(null, "third", false, false, "*!*@web")]
    [InlineData(null, "third", true, true, "$a:alice")]
    [InlineData(null, "third", true, false, null)]
    [InlineData(null, "unsupported", true, true, null)]
    public void Protection_stops_only_the_person_who_flooded(bool? script, string step, bool shared, bool account, string? mask) => OneThread.Run(async () =>
    {
        using var folder = new Folder();
        using var server = new ScriptedServer();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var t = new TestApp(server.Config("#a"), clock: clock, folder: Path.Combine(folder.Path, "data")) { Server = server };
        if (script is { } other)
        {
            await PluginTests.OtherCommand(t, other, step == "kick" ? "kick" : "kickban");
        }

        PluginTests.Install(t, typeof(ChannelGuardPlugin), folder.Path);
        var connecting = t.Network.ConnectAsync();
        await server.Accept("extended-join");
        await server.Expect("JOIN #a");
        if (step != "unsupported")
        {
            await server.Send(":s 005 me EXTBAN=$,ajrxz :ok");
        }

        await server.Send(":me!u@h JOIN #a * :Me", ":s 353 me = #a :@me", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a") is { IsOperator: true }, "the channel");
        var channel = t.Conversation("#a");
        t.App.Current = channel;
        Assert.True(await Commands.TypedAsync(t.App, channel, "/protect on"));
        Assert.True(await Commands.TypedAsync(t.App, channel, "/set ChannelGuard.words spam"));
        if (shared)
        {
            await server.Send(":bob!other@web JOIN #a * :Bob");
        }

        var join = $":ann!u@web JOIN #a {(account ? "alice" : "*")} :Ann";
        await server.Send(join);
        if (script is null)
        {
            await server.Send(":ann!u@web PRIVMSG #a :spam");
            Assert.StartsWith("NOTICE ann ", await server.Expect("NOTICE"), StringComparison.Ordinal);
            clock.Advance(Watch.Grace);
            await server.Send(":ann!u@web PRIVMSG #a :spam");
            Assert.Equal("KICK #a ann :Words that aren't wanted here", await server.Expect("KICK"));
            await server.Send(":me!u@h KICK #a ann :Bye", join);
            clock.Advance(Watch.Grace);
        }
        else
        {
            Assert.True(await Commands.TypedAsync(t.App, channel, "/set ChannelGuard.first " + step));
        }

        var since = server.Received.Count;
        await server.Send(":ann!u@web PRIVMSG #a :spam", ":me!u@h PRIVMSG #a :end");
        await t.Until(() => channel.Lines.Any(l => l.Text == "end"), "the message after the warning");
        Assert.Equal("KICK #a ann :Words that aren't wanted here", await server.Expect("KICK #a ann"));
        var sent = await server.Rest(t, since);
        Assert.Single(sent, l => l.StartsWith("KICK ", StringComparison.Ordinal));
        Assert.DoesNotContain(sent, l => l.StartsWith("PRIVMSG ", StringComparison.Ordinal));
        Assert.Equal(mask is null ? [] : new[] { $"MODE #a +b {mask}" }, sent.Where(l => l.StartsWith("MODE #a +b ", StringComparison.Ordinal)));
        if (shared && mask is null)
        {
            Assert.Contains(channel.Lines, l => l.Text.Contains("share", StringComparison.Ordinal));
        }
    });

    [Theory]
    [InlineData(4, false)]
    [InlineData(1, true)]
    [InlineData(0, true)]
    [InlineData(-1, true)]
    [InlineData(-2, true)]
    public void A_flood_depends_on_when_the_messages_were_sent(int apart, bool flood) => OneThread.Run(async () =>
    {
        using var folder = new Folder();
        using var server = new ScriptedServer();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var t = new TestApp(server.Config("#a"), clock: clock, folder: Path.Combine(folder.Path, "data")) { Server = server };
        PluginTests.Install(t, typeof(ChannelGuardPlugin), folder.Path);
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN #a");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :@me ann", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a") is { IsOperator: true }, "the channel");
        var channel = t.Conversation("#a");
        t.App.Current = channel;
        Assert.True(await Commands.TypedAsync(t.App, channel, "/protect on"));
        Assert.True(await Commands.TypedAsync(t.App, channel, "/set ChannelGuard.flood_lines 8"));
        var since = server.Received.Count;
        for (var i = 0; i < 8; i++)
        {
            t.Network.Handle(new MessageEvent
            {
                Sender = new IrcSource("ann", "u", "h"),
                Conversation = "#a",
                Text = $"message {i}",
                Kind = MessageKind.Message,
                Time = clock.GetUtcNow().AddSeconds(apart switch
                {
                    -1 => i switch { 3 => -90, 5 => 120, _ => 0 },
                    -2 => i == 7 ? 60 : i - 36,
                    _ => (i - 7) * apart,
                }),
            });
            if (i == 6)
            {
                Assert.DoesNotContain(await server.Rest(t, since), l => l.StartsWith("NOTICE ann ", StringComparison.Ordinal));
            }
        }

        var sent = await server.Rest(t, since);
        Assert.Equal(flood ? 1 : 0, sent.Count(l => l.StartsWith("NOTICE ann :#a: Too many messages", StringComparison.Ordinal)));
    });

    [Fact]
    public void The_number_in_the_help_is_the_first_message_too_many() =>
        Assert.Contains("8 messages within", ChannelGuard.HelpText.All, StringComparison.Ordinal);

    /// <summary>All of them are here with one address and without an account, as guests of a web page are.</summary>
    [Fact]
    public void A_flood_is_only_blamed_on_who_made_it() => OneThread.Run(async () =>
    {
        using var folder = new Folder();
        using var server = new ScriptedServer();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var t = new TestApp(server.Config("#a"), clock: clock, folder: Path.Combine(folder.Path, "data")) { Server = server };
        PluginTests.Install(t, typeof(ChannelGuardPlugin), folder.Path);
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN #a");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :@me", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a") is { IsOperator: true }, "the channel");
        var channel = t.Conversation("#a");
        t.App.Current = channel;
        Assert.True(await Commands.TypedAsync(t.App, channel, "/protect on"));
        Assert.True(await Commands.TypedAsync(t.App, channel, "/set ChannelGuard.words spam"));
        Assert.True(await Commands.TypedAsync(t.App, channel, "/set ChannelGuard.flood_seconds 600"));
        string[] Lines(string nick, int count) => [.. Enumerable.Range(0, count).Select(i => $":{nick}!guest@web PRIVMSG #a :{nick} says {i}")];
        await server.Send([":ann!guest@web JOIN #a", ":bob!guest@web JOIN #a", .. Lines("ann", 5), ":ann!guest@web PART #a", .. Lines("bob", 1), ":bob!guest@web PRIVMSG #a :spam"]);
        Assert.StartsWith("NOTICE bob :#a: Words that aren't wanted here", await Ticking(t, server.Expect("NOTICE")), StringComparison.Ordinal);

        // The next guest with that address starts with a warning of their own.
        await server.Send([":dan!dan@home JOIN #a", ":dan!dan@home PRIVMSG #a :spam"]);
        Assert.StartsWith("NOTICE dan ", await Ticking(t, server.Expect("NOTICE")), StringComparison.Ordinal);
        await server.Send([":me!u@h KICK #a dan :Bye", ":dan2!dan@home JOIN #a"]);
        clock.Advance(Watch.Grace);
        await server.Send(":dan2!dan@home PRIVMSG #a :spam");
        Assert.StartsWith("NOTICE dan2 ", await Ticking(t, server.Expect("")), StringComparison.Ordinal);
    });

    [Theory]
    [InlineData("-x+l 50", "+l 10", "+l 50")]
    [InlineData("+l-x 50", "+l 10", "+l 50")]
    [InlineData("-x+l 50", "+xl 7 10", "-x+l 7 50")]
    [InlineData("+l-x 50", "+xl 7 10", "+l-x 50 7")]
    [InlineData("+xl 8 50", "+xl 7 10", "+x+l 8 50")]
    [InlineData("-k+l 50", "+l 10", "+l 50")]
    [InlineData("-k+l 50", "+kl key 10", "-k+l key 50")]
    [InlineData("+l-k 50", "+kl key 10", "+l-k 50 key")]
    public void Removing_a_mode_leaves_the_value_for_the_limit(string modes, string before, string expected) => OneThread.Run(async () =>
    {
        using var folder = new Folder();
        using var server = new ScriptedServer();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var t = new TestApp(server.Config("#a"), clock: clock, folder: Path.Combine(folder.Path, "data")) { Server = server };
        PluginTests.Install(t, typeof(ChannelGuardPlugin), folder.Path);
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN #a");
        await server.Send(":s 005 me CHANMODES=b,xk,l,nt :ok", ":me!u@h JOIN #a", ":s 353 me = #a :@me", ":s 366 me #a :End", ":s 324 me #a " + before);
        await connecting;
        await t.Until(() => t.Network.Find("#a") is { IsOperator: true, KnowsModes: true }, "the channel");
        var channel = t.Conversation("#a");
        t.App.Current = channel;
        var since = server.Received.Count;
        Assert.True(await Commands.TypedAsync(t.App, channel, "/modelock " + modes));
        clock.Advance(TimeSpan.FromSeconds(2));
        t.App.Tick();
        Assert.Equal("MODE #a " + expected, Assert.Single(await server.Rest(t, since), l => l.StartsWith("MODE #a ", StringComparison.Ordinal)));
    });

    [Theory]
    [InlineData("+nn", "n")]
    [InlineData("+n-n", "n")]
    [InlineData("+ll 5 6", "l")]
    [InlineData("+Z", "Z")]
    [InlineData("+s", "s")]
    public void Only_modes_the_channel_can_keep_are_accepted(string modes, string letter) => OneThread.Run(async () =>
    {
        using var folder = new Folder();
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config("#a"), folder: Path.Combine(folder.Path, "data")) { Server = server };
        var it = PluginTests.Install(t, typeof(ChannelGuardPlugin), folder.Path);
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN #a");
        await server.Send(":s 005 me CHANMODES=b,x,l,nt :ok", ":me!u@h JOIN #a", ":s 353 me = #a :@me", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a") is { IsOperator: true }, "the channel");
        var channel = t.Conversation("#a");
        t.App.Current = channel;
        Assert.True(await Commands.TypedAsync(t.App, channel, "/modelock +nt"));
        Assert.False(await Commands.TypedAsync(t.App, channel, "/modelock " + modes));
        Assert.Contains(letter, t.App.Announcer.Last, StringComparison.Ordinal);
        Assert.Equal("+nt", it.Read(it.SettingsOf(channel).Single(o => o.Name == "mode_lock"), channel));
    });

    [Fact]
    public void Ten_changes_in_an_hour_also_end_a_quarrel() => OneThread.Run(async () =>
    {
        using var folder = new Folder();
        using var server = new ScriptedServer();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var t = new TestApp(server.Config("#a"), clock: clock, folder: Path.Combine(folder.Path, "data")) { Server = server };
        PluginTests.Install(t, typeof(ChannelGuardPlugin), folder.Path);
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN #a");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :@me ann", ":s 366 me #a :End", ":s 324 me #a +n");
        await connecting;
        await t.Until(() => t.Network.Find("#a") is { IsOperator: true, KnowsModes: true }, "the channel");
        var channel = t.Conversation("#a");
        t.App.Current = channel;
        Assert.True(await Commands.TypedAsync(t.App, channel, "/modelock +n"));
        for (var i = 0; i < 11; i++)
        {
            clock.Advance(TimeSpan.FromMinutes(i == 1 ? 61 : 2));
            await server.Send(":ann!u@h MODE #a -n");
            await t.Until(() => !channel.HasMode('n'), "the change");
            var since = server.Received.Count;
            clock.Advance(TimeSpan.FromSeconds(2));
            t.App.Tick();
            if (i == 10)
            {
                Assert.Contains(channel.Lines, l => l.Text.EndsWith("Type /modelock +n to go on", StringComparison.Ordinal));
                Assert.DoesNotContain(await server.Rest(t, since), l => l.StartsWith("MODE #a +", StringComparison.Ordinal));
            }
            else
            {
                Assert.Equal("MODE #a +n", Assert.Single(await server.Rest(t, since), l => l.StartsWith("MODE #a +", StringComparison.Ordinal)));
                await server.Send(":me!u@h MODE #a +n");
                await t.Until(() => channel.HasMode('n'), "the mode");
            }
        }

        Assert.True(await Commands.TypedAsync(t.App, channel, "/modelock +n"));
        clock.Advance(TimeSpan.FromSeconds(2));
        t.App.Tick();
        Assert.Equal("MODE #a +n", await server.Expect("MODE #a +n"));
    });

    [Fact]
    public void A_quarrel_about_modes_ends_until_the_user_wants_them_again() => OneThread.Run(async () =>
    {
        using var folder = new Folder();
        using var server = new ScriptedServer();
        var clock = new FakeTimeProvider(DateTimeOffset.UnixEpoch.AddYears(56));
        await using var t = new TestApp(server.Config("#a"), clock: clock, folder: Path.Combine(folder.Path, "data")) { Server = server };
        PluginTests.Install(t, typeof(ChannelGuardPlugin), folder.Path);
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN #a");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :@me ann", ":s 366 me #a :End", ":s 324 me #a +n");
        await connecting;
        await t.Until(() => t.Network.Find("#a") is { IsOperator: true, KnowsModes: true }, "the channel");
        var channel = t.Conversation("#a");
        t.App.Current = channel;
        Task<bool> Type(string text) => Commands.TypedAsync(t.App, channel, text);
        void Pass(int seconds)
        {
            for (var i = 0; i < seconds; i++)
            {
                clock.Advance(TimeSpan.FromSeconds(1));
                t.App.Tick();
            }
        }

        async Task Restored()
        {
            Pass(2);
            Assert.Equal("MODE #a +n", await server.Expect("MODE #a +n"));
            await server.Send(":me!u@h MODE #a +n");
            await t.Until(() => channel.HasMode('n'), "the mode");
        }

        async Task Quarrel(string end)
        {
            var before = channel.Lines.Count(l => l.Text.EndsWith(end, StringComparison.Ordinal));
            for (var i = 0; i < 4; i++)
            {
                await server.Send(":ann!u@h MODE #a -n");
                await t.Until(() => !channel.HasMode('n'), "the change");
                if (i < 3)
                {
                    await Restored();
                }
            }

            Pass(2);
            Assert.Equal(before + 1, channel.Lines.Count(l => l.Text.EndsWith(end, StringComparison.Ordinal)));
        }

        Assert.True(await Type("/modelock +n"));
        await Quarrel("waits for a minute");
        Pass(60);
        await Restored();

        // One that is long ago doesn't count.
        Pass(3700);
        await Quarrel("waits for a minute");
        Pass(60);
        await Restored();
        Pass(61);
        await Quarrel("Type /modelock +n to go on");
        Pass(120);
        Assert.False(channel.HasMode('n'));
        Assert.True(await Type("/modelock"));
        Assert.Contains("isn't kept in #a any more", t.Listener.Said[^1], StringComparison.Ordinal);

        // The same modes again.
        Assert.True(await Type("/modelock +n"));
        Assert.EndsWith("#a keeps +n", t.Listener.Said[^1], StringComparison.Ordinal);
        await Restored();
        Pass(61);
        await Quarrel("waits for a minute");
    });

    [Fact]
    public void Everyone_who_has_to_be_looked_up_is() => OneThread.Run(async () =>
    {
        using var folder = new Folder();
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config("#a"), clock: null, folder: Path.Combine(folder.Path, "data")) { Server = server };
        PluginTests.Install(t, typeof(ChannelGuardPlugin), folder.Path);
        var connecting = t.Network.ConnectAsync();
        string[] nicks = ["p1", "p2", "p3", "p4", "p5", "p6", "p7"];
        await server.Accept();
        await server.Expect("JOIN #a");
        await server.Send(":me!u@h JOIN #a", $":s 353 me = #a :@me {string.Join(' ', nicks)}", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a") is { IsOperator: true }, "the channel");
        var channel = t.Conversation("#a");
        t.App.Current = channel;
        Assert.True(await Commands.TypedAsync(t.App, channel, "/set ChannelGuard.voices " + string.Join(" ", nicks)));
        var asked = new List<string>();
        var voiced = new List<string>();
        while (voiced.Count < nicks.Length)
        {
            var line = (await Ticking(t, server.Expect(""))).Split(' ');
            if (line is ["WHOIS", .., var nick])
            {
                asked.Add(nick);
                await server.Send($":s 311 me {nick} u h{nick} * :P", $":s 330 me {nick} {nick} :is logged in as", $":s 318 me {nick} :End");
            }
            else if (line is ["MODE", "#a", ['+', ..], .. var given])
            {
                voiced.AddRange(given);
                await server.Send($":me!u@h {string.Join(' ', line)}");
            }
        }

        Assert.Equal(nicks, voiced.Order());
        Assert.Equal(nicks, asked.Order());
    });

    /// <summary>Voice for people that are known by an account or an address, and for everyone who joins.</summary>
    [Fact]
    public void Voice_is_given_to_the_right_people_once() => OneThread.Run(async () =>
    {
        using var folder = new Folder();
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config("#a"), clock: null, folder: Path.Combine(folder.Path, "data")) { Server = server };
        PluginTests.Install(t, typeof(ChannelGuardPlugin), folder.Path);
        var connecting = t.Network.ConnectAsync();

        // A server that doesn't say with a join who is logged in.
        await server.Accept();
        await server.Expect("JOIN #a");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :@me cat dan eve", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a") is { IsOperator: true }, "the channel");
        var channel = t.Conversation("#a");
        t.App.Current = channel;
        Task<bool> Type(string text) => Commands.TypedAsync(t.App, channel, text);

        // Someone without an account is known by their address, and gets it right away.
        Assert.True(await Asking(server, Type("/autovoice add dan"), "dan", ":s 311 me dan ~d host9 * :Dan"));
        Assert.Contains("known by their address: added *!~d@host9", t.Listener.Said[^1], StringComparison.Ordinal);
        await server.Send(":dan!~d@host9 PRIVMSG #a :hi");
        await server.Send(":dan!~d@host9 PART #a", ":dan!~d@host9 JOIN #a");
        Assert.Equal("MODE #a +v dan", await Ticking(t, server.Expect("MODE #a")));
        await server.Send(":me!u@h MODE #a +v dan");

        // Another operator took it, so it isn't given again until dan is here anew.
        await server.Send(":cat!c@host5 MODE #a -v dan");
        await t.Until(() => channel.FindPerson("dan")!.Status.Length == 0, "the voice to go");
        await server.Send(":dan!~d@host9 NICK dan2");
        await t.Until(() => channel.FindPerson("dan2") is not null, "the new nick");

        // Someone with an account that the server doesn't tell of is asked about.
        Assert.True(await Asking(server, Type("/autovoice add eve"), "eve", ":s 311 me eve e host7 * :Eve", ":s 330 me eve evesaccount :is logged in as"));
        Assert.Contains("by the account evesaccount", t.Listener.Said[^1], StringComparison.Ordinal);
        var voiced = Ticking(t, server.Expect("MODE #a"));
        Assert.Equal("MODE #a +v eve", await voiced);
        await server.Send(":me!u@h MODE #a +v eve");

        // The same nick with another account isn't the same person, and nothing was sent for dan2.
        await server.Send(":eve!e@host7 PART #a");
        await server.Send(":eve!x@host8 JOIN #a");
        await Ticking(t, server.Expect("WHOIS eve"));
        await server.Send(":s 311 me eve x host8 * :Not Eve", ":s 330 me eve another :is logged in as", ":s 318 me eve :End");

        // Everyone who joins, and none of those who are here.
        Assert.True(await Type("/autovoice add *"));
        await server.Send(":fay!f@host1 JOIN #a", ":gus!g@host2 JOIN #a");
        Task<string> next = server.Expect("");
        while (!(await Ticking(t, next)).StartsWith("MODE", StringComparison.Ordinal))
        {
            // They are asked about first.
            if (next.Result.Split(' ') is ["WHOIS", .., var nick])
            {
                await server.Send($":s 318 me {nick} :End");
            }

            next = server.Expect("");
        }

        Assert.Equal("MODE #a +vv fay gus", next.Result);
        Assert.True(await Type("/autovoice"));
        Assert.Contains("everyone who joins", t.Listener.Said[^1], StringComparison.Ordinal);
        Assert.True(await Type("/autovoice remove evesaccount"));
        Assert.False(await Type("/autovoice remove evesaccount"));
        Assert.False(await Type("/autovoice add"));
    });

    [Fact]
    public void Op_is_not_given_to_someone_removed_after_the_first_line() => OneThread.Run(async () =>
    {
        using var folder = new Folder();
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config("#a"), folder: Path.Combine(folder.Path, "data")) { Server = server };
        var plugin = new ChannelGuardPlugin();
        Apart.Start(t, plugin, "ChannelGuard");
        var connecting = t.Network.ConnectAsync();
        await server.Accept("extended-join");
        await server.Expect("JOIN #a");
        await server.Send(":s 005 me MODES=1 :ok", ":me!u@h JOIN #a * :Me", ":s 353 me = #a :@me", ":s 366 me #a :End",
            ":ann!a@h JOIN #a alice :Ann", ":bob!b@h JOIN #a bob :Bob", ":cat!c@h JOIN #a cat :Cat");
        await connecting;
        await t.Until(() => t.Network.Find("#a")?.FindPerson("cat") is not null, "all three people");
        var channel = t.Conversation("#a");
        t.App.Current = channel;
        Assert.True(await Commands.TypedAsync(t.App, channel, "/set ChannelGuard.ops alice bob cat"));
        var since = server.Received.Count;
        var first = "";
        var removed = "";
        async Task Send(string[] words)
        {
            Assert.True(await t.Network.SendAsync("MODE", words));
            if (first.Length == 0)
            {
                first = await server.Expect("MODE #a +o ");
                removed = first.EndsWith(" bob", StringComparison.Ordinal) ? "cat" : "bob";
                Assert.True(await Commands.TypedAsync(t.App, channel, "/autoop remove " + removed));
            }
        }

        await plugin.GreetAsync(channel, new() { [""] = false }, Send);
        var modes = (await server.Rest(t, since)).Where(l => l.StartsWith("MODE #a +", StringComparison.Ordinal));
        Assert.Contains(removed, new[] { "bob", "cat" });
        Assert.Equal(new[] { "ann", "bob", "cat" }.Except([removed]).Select(n => "MODE #a +o " + n).Order(), modes.Order());
    });

    /// <summary>What was found out about someone is only good for who they were then.</summary>
    [Fact]
    public void Op_is_only_for_the_account_that_someone_has_now() => OneThread.Run(async () =>
    {
        using var folder = new Folder();
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config("#a"), clock: null, folder: Path.Combine(folder.Path, "data")) { Server = server };
        var it = PluginTests.Install(t, typeof(ChannelGuardPlugin), folder.Path);
        var connecting = t.Network.ConnectAsync();
        await server.Accept("extended-join account-notify");
        await server.Expect("JOIN #a");
        await server.Send(":me!u@h JOIN #a * :Me", ":s 353 me = #a :me ann bob @cat dan eve", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a") is { IsIn: true }, "the channel");
        var channel = t.Conversation("#a");
        t.App.Current = channel;
        Task<bool> Type(string text) => Commands.TypedAsync(t.App, channel, text);
        string[] Who(string nick, string account) => [$":s 311 me {nick} u h{nick} * :P", $":s 330 me {nick} {account} :is logged in as"];

        // Without op nothing can be given yet. One of them has another account by then, one is logged out, and one is someone else.
        foreach (var nick in new[] { "ann", "bob", "dan" })
        {
            Assert.True(await Asking(server, Type("/autoop add " + nick), nick, Who(nick, nick + "saccount")));
        }

        await server.Send(":ann!u@hann ACCOUNT other", ":bob!u@hbob ACCOUNT bobsaccount", ":bob!u@hbob ACCOUNT *", ":dan!u@hdan PART #a", ":dan!u@hdan JOIN #a * :Dan");
        Assert.True(await Asking(server, Type("/autoop add eve"), "eve", Who("eve", "evesaccount")));
        await server.Send(":cat!c@h MODE #a +o me");
        Assert.Equal("MODE #a +o eve", await Ticking(t, server.Expect("MODE #a +")));
        await server.Send(":me!u@h MODE #a +o eve");

        // An account that is written like the nick of someone else is the one that goes, and never more than one.
        Assert.True(await Type("/autoop add *!*@*.example.org"));
        await server.Send(":fay!f@home.example.org JOIN #a annsaccount :Fay", ":bobsaccount!u@h9 JOIN #a dansaccount :Not Bob");
        await t.Until(() => channel.FindPerson("bobsaccount") is not null, "the others");
        var ops = it.SettingsOf(channel).Single(o => o.Name == "ops");
        Assert.False(await Type("/autoop remove fay"));
        Assert.EndsWith("Say which one, such as /autoop remove annsaccount", t.Listener.Said[^1], StringComparison.Ordinal);
        Assert.True(await Type("/autoop remove bobsaccount"));
        Assert.EndsWith("Removed bobsaccount. Whoever is bobsaccount here now is still listed as dansaccount", t.Listener.Said[^1], StringComparison.Ordinal);
        Assert.Equal("annsaccount\ndansaccount\nevesaccount\n*!*@*.example.org", it.Read(ops, channel));
        Assert.True(await Type("/autoop remove bobsaccount"));
        Assert.Equal("annsaccount\nevesaccount\n*!*@*.example.org", it.Read(ops, channel));
    });

    /// <summary>Not every server tells of a log-out, so what is known from a while ago is asked again.</summary>
    [Fact]
    public void Someone_is_asked_about_again_after_a_while() => OneThread.Run(async () =>
    {
        using var folder = new Folder();
        using var server = new ScriptedServer();
        var clock = new FakeTimeProvider(DateTimeOffset.UnixEpoch.AddYears(56));
        await using var t = new TestApp(server.Config("#a"), clock: clock, folder: Path.Combine(folder.Path, "data")) { Server = server };
        PluginTests.Install(t, typeof(ChannelGuardPlugin), folder.Path);
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN #a");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :me ann bob", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a") is { IsIn: true }, "the channel");
        var channel = t.Conversation("#a");
        t.App.Current = channel;
        foreach (var nick in new[] { "ann", "bob" })
        {
            Assert.True(await Asking(server, Commands.TypedAsync(t.App, channel, "/autoop add " + nick), nick, $":s 311 me {nick} u h{nick} * :P", $":s 330 me {nick} {nick}saccount :is logged in as"));
        }

        void Pass(int seconds)
        {
            for (var i = 0; i < seconds; i++)
            {
                clock.Advance(TimeSpan.FromSeconds(1));
                t.App.Tick();
            }
        }

        Pass(120);
        await server.Send(":cat!c@h MODE #a +o me");
        await t.Until(() => channel.IsOperator, "op");
        Pass(5);
        await server.Expect("WHOIS ann");
        await server.Expect("WHOIS bob");
        await server.Send(":s 311 me ann u hann * :P", ":s 318 me ann :End", ":s 311 me bob u hbob * :P", ":s 330 me bob bobsaccount :is logged in as", ":s 318 me bob :End");
        Assert.Equal("MODE #a +o bob", await server.Expect("MODE #a +"));
    });

    [Fact]
    public void Nothing_is_given_once_the_plugin_is_unloaded() => OneThread.Run(async () =>
    {
        using var folder = new Folder();
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config("#a"), clock: null, folder: Path.Combine(folder.Path, "data")) { Server = server };
        var it = PluginTests.Install(t, typeof(ChannelGuardPlugin), folder.Path);
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN #a");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :@me ann", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a") is { IsOperator: true }, "the channel");
        t.App.Current = t.Conversation("#a");
        Assert.True(await Commands.TypedAsync(t.App, t.App.Current, "/set ChannelGuard.ops ann"));
        await Ticking(t, server.Expect("WHOIS ann"));
        t.App.Extensions.Unload(it);
        await server.Send(":s 311 me ann u h * :Ann", ":s 330 me ann ann :is logged in as", ":s 318 me ann :End", ":ann!u@h PRIVMSG #a :hi");
        await t.Until(() => t.Conversation("#a").Lines.Any(l => l.Text == "hi"), "what came after it");
        Assert.DoesNotContain(await server.Rest(t), l => l.StartsWith("MODE #a +", StringComparison.Ordinal));
    });

    /// <summary>An old version took a key too, and it was in every copy of the settings from then on.</summary>
    [Fact]
    public void A_key_that_was_kept_is_deleted() => OneThread.Run(async () =>
    {
        using var folder = new Folder();
        const string Name = "ChannelGuard.mode_lock";
        var network = new NetworkConfig { Name = "Net", Host = "irc.test", Nick = "me" };
        network.Conversations.Add(new() { Name = "#a", Added = new() { [Name] = "+ntk madeUpKey", ["ChannelGuard.protect"] = "on" } });
        network.Conversations.Add(new() { Name = "#b", Added = new() { [Name] = "+nt-k" } });
        var clock = new FakeTimeProvider(DateTimeOffset.UnixEpoch.AddYears(56));
        await using var t = new TestApp(clock: clock, settings: new Settings { Networks = [network] }, folder: Path.Combine(folder.Path, "data"));
        PluginTests.Install(t, typeof(ChannelGuardPlugin), folder.Path);
        Assert.Equal(["ChannelGuard.protect"], network.Conversations[0].Added.Keys);
        Assert.Equal("+nt-k", network.Conversations[1].Added[Name]);
        for (var i = 0; i < 6; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            t.App.Tick();
        }

        var told = Assert.Single(t.Network.Server.Lines, l => l.Text.Contains("backups", StringComparison.Ordinal)).Text;
        Assert.StartsWith("The modes of #a on Net aren't kept any more", told, StringComparison.Ordinal);
        Assert.DoesNotContain("madeUpKey", told, StringComparison.Ordinal);
    });

    /// <summary>Answers what a command asks the server about someone.</summary>
    private static async Task<bool> Asking(ScriptedServer server, Task<bool> command, string nick, params string[] lines)
    {
        await server.Expect("WHOIS " + nick);
        await server.Send([.. lines, $":s 318 me {nick} :End"]);
        return await command;
    }

    private static async Task<string> Ticking(TestApp t, Task<string> expected)
    {
        while (!expected.IsCompleted)
        {
            t.App.Tick();
            await Task.Delay(50);
        }

        return await expected;
    }

    private sealed class Folder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("applecat-test-").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
