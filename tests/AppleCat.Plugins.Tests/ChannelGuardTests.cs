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
            Assert.Null(watch.See("ann", $"message {i}", Usual));
        }

        Assert.Equal([null, null, null, null, null, "Too many messages at once"], Enumerable.Range(0, 6).Select(i => watch.See("bob", $"line {i}", Usual)));
        Assert.Null(watch.See("eve", "Buy this", Usual));
        clock.Advance(TimeSpan.FromSeconds(20));
        Assert.Null(watch.See("eve", "buy this ", Usual));
        clock.Advance(TimeSpan.FromSeconds(20));
        Assert.Equal("Saying the same again and again", watch.See("eve", "BUY THIS", Usual));
        Assert.All(Enumerable.Range(0, 50), _ => Assert.Null(watch.See("dan", "same", Usual with { FloodLines = 0, RepeatTimes = 0 })));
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
    public void Capitals_and_unwanted_words_are_noticed(string text, string? reason) => Assert.Equal(reason, Watching().Watch.See("ann", text, Usual));

    [Fact]
    public void Offences_add_up_until_they_are_long_ago_and_lines_on_their_way_do_not_count()
    {
        var (watch, clock) = Watching();
        Assert.Equal(1, watch.Offend("ann", TimeSpan.FromMinutes(10)));
        Assert.Null(watch.See("ann", "spam", Usual));
        clock.Advance(Watch.Grace);
        Assert.NotNull(watch.See("ann", "spam", Usual));
        Assert.Equal(2, watch.Offend("ann", TimeSpan.FromMinutes(10)));
        clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(1, watch.Offend("ann", TimeSpan.FromMinutes(10)));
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
        PluginTests.Install(t, typeof(ChannelGuardPlugin), folder.Path);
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
        Assert.True(await Type("/autoop add annsaccount"));
        Assert.False(await Type("/autoop add ann!*@*"));
        Assert.False(await Type("/autovoice add bob"));
        Assert.Contains("isn't logged in", t.Listener.Said[^1], StringComparison.Ordinal);
        await server.Send(":ann!u@host1 JOIN #a annsaccount :Ann", ":annsaccount!u@host2 JOIN #a * :Not Ann");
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
            return channel.Lines.Any(l => l.Text.StartsWith("bob3 has the same address as", StringComparison.Ordinal));
        }, "the clones");
        Assert.True(await Type("/clones"));
        Assert.Contains("have the same address", t.Listener.Said[^1], StringComparison.Ordinal);
        Assert.False(await Commands.TypedAsync(t.App, t.Network.Server, "/clones"));
    });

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
