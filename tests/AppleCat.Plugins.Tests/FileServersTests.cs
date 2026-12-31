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

using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Core.Tests;
using AppleCat.Irc.Protocol;
using AppleCat.Irc.Session;
using FileServers;
using Microsoft.Extensions.Time.Testing;

namespace AppleCat.Plugins.Tests;

public sealed class FileServersTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-test-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData("#1   25x [700M] Cat.Song.tar", "bot", 1, "Cat.Song.tar", "700M", "xdcc send #1")]
    [InlineData("\u0002#12\u0002  3x [<1K] \u000304notes.txt\u0003 ", "bot", 12, "notes.txt", "1K", "xdcc send #12")]
    [InlineData("#104 0x [ 1.4G ] A long name.mkv", "bot", 104, "A long name.mkv", "1.4G", "xdcc send #104")]
    [InlineData("!Ann Cat Song.mp3  ::INFO:: 5.2MB 320Kbps", "Ann", 0, "Cat Song.mp3", "5.2MB", "!Ann Cat Song.mp3")]
    [InlineData("!Ann Cat Song.mp3 ::INFO:: ", "Ann", 0, "Cat Song.mp3", "", "!Ann Cat Song.mp3")]
    public void Offers_are_read(string line, string bot, int number, string name, string size, string request)
    {
        var offer = FileOffers.Read(line, "bot", isFromList: false);
        Assert.Equal((bot, number, name, size, request), (offer!.Bot, offer.Number, offer.Name, offer.Size, offer.Request));
        Assert.Equal(number == 0, offer.IsToChannel);
    }

    [Theory]
    [InlineData("!Ann Cat Song.mp3 ::INFO:: 5MB", "ann", false, true)]
    [InlineData("!Ann Cat Song.mp3 ::INFO:: 5MB", "eve", false, false)]
    [InlineData("!Ann Cat Song.mp3", "eve", true, false)]
    [InlineData("!Ann Cat Song.mp3", "Ann", true, true)]
    [InlineData("#1 2x [1M] a.txt", "eve", false, true)]
    public void Bots_only_offer_files_of_their_own(string line, string sender, bool isPrivate, bool isOffer) => Assert.Equal(isOffer, FileOffers.Said(line, sender, isPrivate) is not null);

    [Theory]
    [InlineData("#1 fan of cats")]
    [InlineData("#cats is a good channel")]
    [InlineData("!Ann Cat Song.mp3")]
    [InlineData("!help")]
    [InlineData("#0 1x [1M] a.txt")]
    [InlineData("hello there")]
    public void What_people_write_is_no_offer(string line) => Assert.Null(FileOffers.Read(line, "ann", isFromList: false));

    [Theory]
    [InlineData("3", new[] { 3 })]
    [InlineData("#3, 5-7 3", new[] { 3, 5, 6, 7 })]
    [InlineData("7-5", null)]
    [InlineData("1-100000", null)]
    [InlineData("abc", null)]
    [InlineData("", null)]
    public void Numbers_are_read(string text, int[]? numbers) => Assert.Equal(numbers, FileOffers.Numbers(text));

    [Fact]
    public async Task Lists_are_read_from_text_and_zip_files()
    {
        var cancel = TestContext.Current.CancellationToken;
        const string Text = "My list\r\n!Ann Cat Song.mp3  ::INFO:: 5.2MB\r\n!Ann Dog Song.mp3\r\nTotal: 2\r\n";
        var (plain, zipped) = (Path.Combine(_folder, "list.txt"), Path.Combine(_folder, "list.zip"));
        await File.WriteAllTextAsync(plain, Text, cancel);
        await using (var zip = await ZipFile.OpenAsync(zipped, ZipArchiveMode.Create, cancel))
        {
            await using var entry = await zip.CreateEntry("list.txt").OpenAsync(cancel);
            await entry.WriteAsync(Encoding.UTF8.GetBytes(Text), cancel);
        }

        foreach (var path in new[] { plain, zipped })
        {
            Assert.Equal(["Cat Song.mp3", "Dog Song.mp3"], (await FileOffers.ReadListAsync(path, "Ann", cancellation: cancel)).Offers.Select(o => o.Name));
        }

        await File.WriteAllTextAsync(zipped, "not a zip file", cancel);
        await Assert.ThrowsAsync<InvalidDataException>(() => FileOffers.ReadListAsync(zipped, "Ann", cancellation: cancel));
    }

    /// <summary>A line that can't be read is skipped, and so is what is there twice.</summary>
    [Fact]
    public async Task Lists_that_are_odd_or_long_are_read_as_far_as_that_makes_sense()
    {
        var cancel = TestContext.Current.CancellationToken;
        var (plain, zipped) = (Path.Combine(_folder, "list.txt"), Path.Combine(_folder, "list.zip"));
        await File.WriteAllTextAsync(plain, string.Concat(Enumerable.Repeat("#\u0661  2x [1M] cat.txt\n#1  2x [1M] cat.txt\n#2  \u0662x [1M] dog.txt\n#3  2x [1M] bird.txt\n", 1000)), cancel);
        var (offers, isCut) = await FileOffers.ReadListAsync(plain, "Bot", cancellation: cancel);
        Assert.Equal([(1, "cat.txt"), (3, "bird.txt")], offers.Select(o => (o.Number, o.Name)));
        Assert.False(isCut);
        Assert.False((await FileOffers.ReadListAsync(plain, "Bot", most: 2, cancellation: cancel)).IsCut);
        (offers, isCut) = await FileOffers.ReadListAsync(plain, "Bot", most: 1, cancellation: cancel);
        Assert.Equal((1, true), (offers.Count, isCut));

        await using (var zip = await ZipFile.OpenAsync(zipped, ZipArchiveMode.Create, cancel))
        {
            for (var i = 1; i <= 3; i++)
            {
                await using var entry = await zip.CreateEntry($"{i}.txt").OpenAsync(cancel);
                await entry.WriteAsync(Encoding.UTF8.GetBytes($"#{i}  1x [1M] cat{i}.txt\n#{i + 10}  1x [1M] dog{i}.txt\n"), cancel);
            }
        }

        (offers, isCut) = await FileOffers.ReadListAsync(zipped, "Bot", most: 3, cancellation: cancel);
        Assert.Equal([1, 11, 2], offers.Select(o => o.Number));
        Assert.True(isCut);
    }

    [Theory]
    [InlineData("cat song.txt", "Cat_Song.txt", true)]
    [InlineData("Cat: a song?.mp3", "Cat_a_song.mp3", true)]
    [InlineData("readme-exe", "readme.exe", false)]
    [InlineData("cat.txt", "cat.txt.exe", false)]
    [InlineData("song (1).mp3", "song 1.mp3", false)]
    [InlineData("??", "**", false)]
    public void Another_ending_is_another_file(string wanted, string sent, bool isSame) => Assert.Equal(isSame, FileOffers.IsSame(wanted, sent));

    /// <summary>A program that shows a list.</summary>
    internal sealed class Shown : IClientActions
    {
        public ListContent? List { get; private set; }

        public IReadOnlyList<ClientAction> Actions => [];

        public string Input { get; set; } = "";

        public string? Bind(string action, string? keys) => null;

        public Task<IReadOnlyList<string>?> AskAsync(Question question) => Task.FromResult<IReadOnlyList<string>?>(null);

        public bool ShowList(ListContent list)
        {
            List = list;
            return true;
        }
    }

    /// <summary>What is asked for in a channel is read by everyone there.</summary>
    [Fact]
    public void A_file_is_asked_for_only_where_it_was_offered() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var t = new TestApp(server.Config("#a", "#b"), clock: clock, folder: Path.Combine(_folder, "data")) { Server = server };
        PluginTests.Install(t, typeof(FileServersPlugin), _folder);
        t.App.Files.AllowsThisComputer = true;
        t.App.Preferences.FileFolder = Path.Combine(_folder, "files");
        var client = new Shown();
        t.App.Client = client;
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :me Bot", ":s 366 me #a :End", ":me!u@h JOIN #b", ":s 353 me = #b :me Bot", ":s 366 me #b :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a")?.FindPerson("Bot") is not null && t.Network.Find("#b")?.FindPerson("Bot") is not null, "the channels");
        t.App.Current = t.Conversation("#b");
        Task<bool> Type(string text) => Commands.TypedAsync(t.App, t.Conversation("#b"), text);
        t.Network.Handle(Said("Bot", "!Bot Cat Song.mp3  ::INFO:: 5.2MB"));
        t.Network.Handle(Said("Bot", "!Bot Dog Song.mp3  ::INFO:: 5.2MB"));
        Assert.True(await Type("/packs cat"));
        var get = client.List!.Buttons[0];
        get.Run(client.List.Rows);
        Assert.Equal("PRIVMSG #a :!Bot Cat Song.mp3", await server.Expect("PRIVMSG"));
        Assert.True(await Type("/packs stop"));
        await server.Send(":me!u@h PART #a");
        await t.Until(() => t.Network.Find("#a") is not { IsIn: true }, "leaving");
        Assert.True(await Type("/packs dog"));
        get.Run(client.List.Rows);
        Assert.True(await Type("/packs wanted"));
        Assert.EndsWith("waiting for #a", Assert.Single(client.List.Rows).Text, StringComparison.Ordinal);
        Assert.True(await Type("/set FileServers.patience 1"));
        clock.Advance(TimeSpan.FromSeconds(59));
        Assert.True(await Type("/packs wanted"));
        Assert.EndsWith("waiting for #a", Assert.Single(client.List.Rows).Text, StringComparison.Ordinal);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(await Type("/packs wanted"));
        Assert.EndsWith("failed: Bot offered it in #a, and you or the bot aren't there now", Assert.Single(client.List.Rows).Text, StringComparison.Ordinal);

        // Nobody knows the name of a pack that is asked for by its number, whatever the bot calls it.
        Assert.True(await Type("/packs get Bot 3"));
        await server.Expect("PRIVMSG Bot :xdcc send #3");
        await server.Send(":Bot!u@h PRIVMSG me :\u0001DCC SEND pack3 2130706433 1 6\u0001", ":Bot!u@h PRIVMSG me :\u0001DCC SEND pack_3 2130706433 1 6\u0001");
        await t.Until(() => t.App.Files.All.Count == 2, "two files");
        Assert.All(t.App.Files.All, f => Assert.Equal(TransferState.Offered, f.State));
        Assert.True(await Type("/packs stop"));

        // A list that comes after stopping isn't taken any more.
        Assert.True(await Type("/packs list Bot"));
        Assert.Equal("PRIVMSG #b @Bot", await server.Expect("PRIVMSG #b"));
        Assert.True(await Type("/packs stop"));
        await server.Send(":Bot!u@h PRIVMSG me :\u0001DCC SEND list.txt 2130706433 1 6\u0001");
        await t.Until(() => t.App.Files.All.Any(f => f.Name == "list.txt"), "the list");
        Assert.Equal(TransferState.Offered, t.App.Files.All.Single(f => f.Name == "list.txt").State);
        Assert.DoesNotContain(await server.Rest(t), l => l.StartsWith("PRIVMSG #b", StringComparison.Ordinal) && l.Contains("Song", StringComparison.Ordinal));
    });

    /// <summary>In a channel nobody can offer files of others, and neither can a list that a bot sends. One that the user has is taken as it is.</summary>
    [Fact]
    public void A_list_from_a_bot_has_only_its_own_files() => OneThread.Run(async () =>
    {
        const string List = "!Bot Cat Song.mp3\r\n!other Bird Song.mp3  ::INFO:: 9.9MB\r\n!ann Cow Song.mp3\r\n#7  2x [1M] dog.mp3\r\n";
        var bytes = Encoding.UTF8.GetBytes(List);
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config("#a"), folder: Path.Combine(_folder, "data")) { Server = server };
        PluginTests.Install(t, typeof(FileServersPlugin), _folder);
        t.App.Files.AllowsThisComputer = true;
        t.App.Preferences.FileFolder = Path.Combine(_folder, "files");
        var client = new Shown();
        t.App.Client = client;
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :me Bot other", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a")?.FindPerson("Bot") is not null, "the channel");
        var channel = t.Conversation("#a");
        t.App.Current = channel;
        Task<bool> Type(string text) => Commands.TypedAsync(t.App, channel, text);
        t.Network.Handle(Said("other", "!other Bird Song.mp3  ::INFO:: 5.2MB"));

        Assert.True(await Type("/packs list Bot"));
        Assert.Equal("PRIVMSG #a @Bot", await server.Expect("PRIVMSG #a"));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        await server.Send($":Bot!u@h PRIVMSG me :\u0001DCC SEND list.txt 2130706433 {((IPEndPoint)listener.LocalEndpoint).Port} {bytes.Length}\u0001");
        using (var connection = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken))
        {
            await connection.GetStream().WriteAsync(bytes, TestContext.Current.CancellationToken);
            await t.Until(() => t.App.Announcer.Last?.Contains("/packs searches them", StringComparison.Ordinal) == true, "the list");
        }

        Assert.Equal("2 files are in list.txt. /packs searches them. 2 files in it are from others than Bot, and left out", t.App.Announcer.Last);
        Assert.True(await Type("/packs"));
        Assert.Equal(["Bird Song.mp3, 5.2MB, other", "Cat Song.mp3, Bot", "dog.mp3, 1M, Bot #7"], client.List!.Rows.Select(r => r.Text));

        var mine = Path.Combine(_folder, "mine.txt");
        await File.WriteAllTextAsync(mine, List, TestContext.Current.CancellationToken);
        Assert.True(await Type($"/packs read {mine} from Bot"));
        Assert.True(await Type("/packs song"));
        Assert.Equal(["Bird Song.mp3, 9.9MB, other", "Cat Song.mp3, Bot", "Cow Song.mp3, ann"], client.List!.Rows.Select(r => r.Text));
    });

    /// <summary>AppleCat tells plugins nothing of it, and the next file of that bot still has its turn.</summary>
    [Fact]
    public void A_file_that_is_declined_makes_room_for_the_next() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config("#a"), folder: Path.Combine(_folder, "data")) { Server = server };
        PluginTests.Install(t, typeof(FileServersPlugin), _folder);
        var client = new Shown();
        t.App.Client = client;
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :me Bot", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a")?.FindPerson("Bot") is not null, "the channel");
        t.App.Current = t.Conversation("#a");
        Assert.True(await Commands.TypedAsync(t.App, t.App.Current, "/packs get Bot 1,2"));
        Assert.Equal("PRIVMSG Bot :xdcc send #1", await server.Expect("PRIVMSG Bot"));
        await server.Send(":Bot!u@h PRIVMSG me :\u0001DCC SEND cat.txt 2130706433 1 6\u0001");
        await t.Until(() => t.App.Files.All.Count == 1, "the offer");

        // While it is only offered, the user can still take it.
        async Task Pass(int seconds)
        {
            for (var i = 0; i < seconds * 10; i++)
            {
                t.App.Tick();
                await Task.Delay(100, TestContext.Current.CancellationToken);
            }
        }

        await Pass(6);
        Assert.DoesNotContain(await server.Rest(t), l => l.EndsWith("xdcc send #2", StringComparison.Ordinal));
        t.App.Files.Decline(t.App.Files.All[0]);
        await Pass(6);
        Assert.Equal("PRIVMSG Bot :xdcc send #2", await server.Expect("PRIVMSG Bot"));
        Assert.True(await Commands.TypedAsync(t.App, t.App.Current, "/packs wanted"));
        Assert.Equal(["cat.txt, Bot #1, failed: you declined it", "pack 2, Bot #2, asked for"], client.List!.Rows.Select(r => r.Text));
    });

    [Fact]
    public void A_file_keeps_the_newest_offer_even_when_scrolling_back() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var t = new TestApp(server.Config("#a"), clock: clock, folder: Path.Combine(_folder, "data")) { Server = server };
        PluginTests.Install(t, typeof(FileServersPlugin), _folder);
        var client = new Shown();
        t.App.Client = client;
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :me Bot", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a")?.FindPerson("Bot") is not null, "the channel");
        t.App.Current = t.Conversation("#a");
        Task<bool> Type(string text) => Commands.TypedAsync(t.App, t.Network.Server, text);
        var now = clock.GetUtcNow();
        t.Network.Handle(Said("Bot", "#7  2x [6B] current.txt") with { Time = now });
        t.Network.Handle(Said("Bot", "#7  2x [6B] past.txt") with { Time = now.AddDays(-1), IsHistory = true });
        Assert.True(await Type("/packs"));
        Assert.StartsWith("current.txt", Assert.Single(client.List!.Rows).Text, StringComparison.Ordinal);
        t.Network.Handle(Said("Bot", "#7  2x [6B] changed.txt") with { Time = now });
        Assert.True(await Type("/packs"));
        Assert.StartsWith("changed.txt", Assert.Single(client.List.Rows).Text, StringComparison.Ordinal);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_a_new_answer_keeps_a_request_open(bool old) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var t = new TestApp(server.Config("#a"), clock: clock, folder: Path.Combine(_folder, "data")) { Server = server };
        PluginTests.Install(t, typeof(FileServersPlugin), _folder);
        var client = new Shown();
        t.App.Client = client;
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :me Bot", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a")?.FindPerson("Bot") is not null, "the channel");
        t.App.Current = t.Conversation("#a");
        Task<bool> Type(string text) => Commands.TypedAsync(t.App, t.Network.Server, text);
        Assert.True(await Type("/packs get Bot 3"));
        await server.Expect("PRIVMSG Bot :xdcc send #3");
        var since = server.Received.Count;
        t.Network.Handle(Said("Bot", "You are in line") with { Conversation = "Bot", IsHistory = old, Time = clock.GetUtcNow() });
        clock.Advance(FileQueue.Silence);
        Assert.True(await Type("/packs wanted"));
        Assert.Equal(old ? 1 : 0, (await server.Rest(t, since)).Count(l => l == "PRIVMSG Bot :xdcc send #3"));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_bot_that_leaves_after_answering_has_time_to_come_back(bool returns) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var t = new TestApp(server.Config("#a"), clock: clock, folder: Path.Combine(_folder, "data")) { Server = server };
        PluginTests.Install(t, typeof(FileServersPlugin), _folder);
        var client = new Shown();
        t.App.Client = client;
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :me Bot", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a")?.FindPerson("Bot") is not null, "the channel");
        t.App.Current = t.Conversation("#a");
        Task<bool> Type(string text) => Commands.TypedAsync(t.App, t.Network.Server, text);
        Assert.True(await Type("/set FileServers.patience 1"));
        t.Network.Handle(Said("Bot", "!Bot Cat Song.mp3  ::INFO:: 5.2MB"));
        Assert.True(await Type("/packs song"));
        client.List!.Use(client.List.Buttons[0], client.List.Rows);
        await server.Expect("PRIVMSG #a :!Bot Cat Song.mp3");
        t.Network.Handle(Said("Bot", "You are in line") with { Conversation = "Bot" });
        clock.Advance(TimeSpan.FromSeconds(59));
        await server.Send(":Bot!u@h PART #a");
        await t.Until(() => t.Network.Find("#a")?.FindPerson("Bot") is null, "the bot leaving");
        Assert.True(await Type("/packs wanted"));
        var since = server.Received.Count;
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(await Type("/packs wanted"));
        Assert.EndsWith("waiting for #a", Assert.Single(client.List.Rows).Text, StringComparison.Ordinal);
        if (returns)
        {
            await server.Send(":Bot!u@h JOIN #a");
            await t.Until(() => t.Network.Find("#a")?.FindPerson("Bot") is not null, "the bot coming back");
        }
        else
        {
            clock.Advance(TimeSpan.FromSeconds(59));
        }

        Assert.True(await Type("/packs wanted"));
        Assert.Contains(returns ? "asked for" : "failed: Bot offered it in #a", Assert.Single(client.List.Rows).Text, StringComparison.Ordinal);
        Assert.Equal(returns ? 1 : 0, (await server.Rest(t, since)).Count(l => l == "PRIVMSG #a :!Bot Cat Song.mp3"));
    });

    [Fact]
    public void Two_files_wait_through_a_reconnect_and_a_late_join() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var t = new TestApp(server.Config("#a"), clock: clock, folder: Path.Combine(_folder, "data")) { Server = server };
        PluginTests.Install(t, typeof(FileServersPlugin), _folder);
        var client = new Shown();
        t.App.Client = client;
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :me Bot", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a")?.FindPerson("Bot") is not null, "the channel");
        t.App.Current = t.Conversation("#a");
        Task<bool> Type(string text) => Commands.TypedAsync(t.App, t.Network.Server, text);
        t.Network.Handle(Said("Bot", "!Bot Cat Song.mp3  ::INFO:: 5.2MB"));
        t.Network.Handle(Said("Bot", "!Bot Dog Song.mp3  ::INFO:: 5.2MB"));
        Assert.True(await Type("/packs song"));
        client.List!.Use(client.List.Buttons[0], client.List.Rows);
        Assert.Equal("PRIVMSG #a :!Bot Cat Song.mp3", await server.Expect("PRIVMSG"));
        server.Hang();
        await t.Until(() => t.Network.State == AppleCat.Irc.Net.ConnectionState.WaitingToReconnect, "the lost connection");
        Assert.True(await Type("/packs wanted"));
        Assert.All(client.List.Rows, r => Assert.EndsWith("waiting for Net", r.Text, StringComparison.Ordinal));
        t.Network.CheckNow();
        await server.Accept();
        await server.Expect("JOIN");
        // The server can have that before this side knows that it is connected.
        await t.Until(() => t.Network.IsConnected, "the connection");
        var since = server.Received.Count;
        Assert.True(await Type("/packs wanted"));
        Assert.All(client.List.Rows, r => Assert.EndsWith("waiting for #a", r.Text, StringComparison.Ordinal));
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :me", ":s 366 me #a :End");
        await t.Until(() => t.Network.Find("#a")?.IsIn == true, "the channel");
        Assert.True(await Type("/packs wanted"));
        Assert.DoesNotContain(await server.Rest(t, since), l => l.StartsWith("PRIVMSG ", StringComparison.Ordinal));
        await server.Send(":Bot!u@h JOIN #a");
        await t.Until(() => t.Network.Find("#a")?.FindPerson("Bot") is not null, "the bot");
        Assert.True(await Type("/set FileServers.per_bot 2"));
        Assert.True(await Type("/packs wanted"));
        Assert.Equal(["PRIVMSG #a :!Bot Cat Song.mp3", "PRIVMSG #a :!Bot Dog Song.mp3"],
            (await server.Rest(t, since)).Where(l => l.StartsWith("PRIVMSG ", StringComparison.Ordinal)));
    });

    [Theory]
    [InlineData(1999)]
    [InlineData(2000)]
    [InlineData(2001)]
    public void The_list_says_how_many_files_are_missing_and_search_looks_through_all(int count) => OneThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var t = new TestApp(clock: clock, folder: Path.Combine(_folder, "data"));
        PluginTests.Install(t, typeof(FileServersPlugin), _folder);
        var client = new Shown();
        t.App.Client = client;
        for (var i = 1; i <= count; i++)
        {
            var name = i == count ? "zebra" : "cat";
            t.Network.Handle(Said("Bot", $"#{i}  2x [6B] {name}.txt"));
        }

        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/packs txt"));
        var list = client.List!;
        Assert.Equal(Math.Min(count, 2000), list.Rows.Count(r => r.Tag is not null && r.Key.StartsWith("Bot#", StringComparison.Ordinal)));
        if (count == 2001)
        {
            var last = list.Rows[^1];
            Assert.Equal("The first 2000 of 2001. /packs WORDS looks through all", last.Text);
            Assert.False(ListContent.CanUse(list.Buttons[0], last));
            Assert.False(ListContent.CanUse(list.Buttons[1], last));
        }
        else
        {
            Assert.Equal(count, list.Rows.Count);
            Assert.EndsWith($"{count} files", t.App.Announcer.Last, StringComparison.Ordinal);
        }

        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/packs zebra"));
        Assert.StartsWith("zebra.txt", Assert.Single(list.Rows).Text, StringComparison.Ordinal);
    });

    [Fact]
    public void Packs_with_one_name_can_be_told_apart_in_wanted_files() => OneThread.Run(async () =>
    {
        var settings = new Settings { Networks = [new NetworkConfig { Name = "One", Nick = "me" }, new NetworkConfig { Name = "Two", Nick = "me" }] };
        await using var t = new TestApp(settings: settings, folder: Path.Combine(_folder, "data"));
        PluginTests.Install(t, typeof(FileServersPlugin), _folder);
        var client = new Shown();
        t.App.Client = client;
        foreach (var network in t.App.Networks)
        {
            network.Handle(Said("Bot", "#1  2x [6B] cat.txt"));
            network.Handle(Said("Bot", "#2  2x [6B] cat.txt"));
            Assert.True(await Commands.TypedAsync(t.App, network.Server, "/packs get Bot 1,2"));
        }

        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/packs wanted"));
        var rows = client.List!.Rows;
        Assert.Equal(4, rows.Select(r => r.Text).Distinct().Count());
        Assert.StartsWith("cat.txt, Bot #1 on One,", rows[0].Text, StringComparison.Ordinal);
        Assert.StartsWith("cat.txt, Bot #2 on Two,", rows[3].Text, StringComparison.Ordinal);
    });

    [Fact]
    public void A_list_cannot_be_asked_for_without_a_connection() => OneThread.Run(async () =>
    {
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        PluginTests.Install(t, typeof(FileServersPlugin), _folder);
        t.Network.Handle(Said("Bot", "#7  2x [6B] cat.txt"));
        Assert.False(await Commands.TypedAsync(t.App, t.Network.Server, "/packs list Bot"));
        Assert.Contains("Couldn't ask Bot for its list", t.App.Announcer.Last, StringComparison.Ordinal);
    });

    private static MessageEvent Said(string nick, string text) => new() { Sender = new IrcSource(nick, "u", "h"), Conversation = "#a", Text = text, Kind = MessageKind.Message };

    [Fact]
    public void Files_are_found_asked_for_one_at_a_time_and_taken_only_from_the_bot_asked() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config("#a"), folder: Path.Combine(_folder, "data")) { Server = server };
        PluginTests.Install(t, typeof(FileServersPlugin), _folder);
        t.App.Files.AllowsThisComputer = true;
        t.App.Preferences.FileFolder = Path.Combine(_folder, "files");
        var connecting = t.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN #a");
        await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :me Bot ann", ":s 366 me #a :End");
        await connecting;
        await t.Until(() => t.Network.Find("#a")?.FindPerson("Bot") is not null, "the channel");
        var channel = t.Conversation("#a");
        t.App.Current = channel;
        Task<bool> Type(string text) => Commands.TypedAsync(t.App, channel, text);
        t.Listener.Take();

        // Offers can be kept from being read out, and nothing else is.
        Assert.True(await Type("/packs quiet"));
        t.Listener.Take();
        t.Network.Handle(Said("Bot", "#1  2x [6B] cat song.txt"));
        t.Network.Handle(Said("Bot", "#2  2x [6B] dog song.txt"));
        t.Network.Handle(Said("ann", "nice songs"));
        Assert.Contains("nice songs", Assert.Single(t.Listener.Take()), StringComparison.Ordinal);

        Assert.False(await Type("/packs bird"));
        Assert.True(await Type("/packs CAT song"));
        Assert.Contains("! 1 file", t.Listener.Take());
        Assert.False(await Type("/packs get Bot"));
        Assert.True(await Type("/packs get Bot 1-2"));
        Assert.Equal("PRIVMSG Bot :xdcc send #1", await server.Expect("PRIVMSG Bot"));

        // Someone else's file isn't taken, nor another one from the bot.
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        await server.Send($":ann!u@h PRIVMSG me :\u0001DCC SEND cat_song.txt 2130706433 {port} 6\u0001", $":Bot!u@h PRIVMSG me :\u0001DCC SEND evil.exe 2130706433 {port} 6\u0001");
        await t.Until(() => t.App.Files.All.Count == 2, "two offers");
        Assert.All(t.App.Files.All, f => Assert.Equal(TransferState.Offered, f.State));

        // The right one is, though the bot writes its name in another way. Then it's the next one's turn.
        await server.Send($":Bot!u@h PRIVMSG me :\u0001DCC SEND cat_song.txt 2130706433 {port} 6\u0001");
        using (var connection = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken))
        {
            await connection.GetStream().WriteAsync("meow!\n"u8.ToArray(), TestContext.Current.CancellationToken);
            Assert.Equal("PRIVMSG Bot :xdcc send #2", await server.Expect("PRIVMSG Bot"));
        }

        Assert.Equal("meow!\n", await File.ReadAllTextAsync(Path.Combine(_folder, "files", "cat_song.txt"), TestContext.Current.CancellationToken));
        Assert.True(await Type("/packs stop"));
        Assert.Equal("PRIVMSG Bot :xdcc remove #2", await server.Expect("PRIVMSG Bot"));
        Assert.True(await Type("/packs wanted"));
        Assert.True(await Type("/packs list Bot"));
        Assert.Equal("PRIVMSG Bot :xdcc list", await server.Expect("PRIVMSG Bot"));
    });
}
