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
            Assert.Equal(["Cat Song.mp3", "Dog Song.mp3"], (await FileOffers.ReadListAsync(path, "Ann", cancel)).Select(o => o.Name));
        }

        await File.WriteAllTextAsync(zipped, "not a zip file", cancel);
        await Assert.ThrowsAsync<InvalidDataException>(() => FileOffers.ReadListAsync(zipped, "Ann", cancel));
    }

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
