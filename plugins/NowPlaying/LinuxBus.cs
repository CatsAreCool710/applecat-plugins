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
using Tmds.DBus.Protocol;

namespace NowPlaying;

/// <summary>
/// Asks the players themselves. On Linux nearly all of them, and browsers too, tell what they play
/// over D-Bus in the same way, which is called MPRIS.
/// </summary>
internal static class LinuxBus
{
    private const string Prefix = "org.mpris.MediaPlayer2.";
    private static readonly TimeSpan _patience = TimeSpan.FromMilliseconds(400);

    /// <summary>Every player on the bus with this address, by its name there, with all that it says of itself.</summary>
    public static async Task<IReadOnlyList<(string Name, Playing Its, Dictionary<string, VariantValue> All)>> FindAsync(string? address, bool takesStopped)
    {
        if (string.IsNullOrEmpty(address))
        {
            return [];
        }

        using var bus = new DBusConnection(address);
        await bus.ConnectAsync().ConfigureAwait(false);

        // One of them only hands on what another says.
        var names = (await bus.ListServicesAsync().ConfigureAwait(false)).Where(n => n.StartsWith(Prefix, StringComparison.Ordinal) && n != Prefix + "playerctld").Order(StringComparer.Ordinal);
        var all = await Task.WhenAll(names.Select(n => ReadAsync(bus, n, takesStopped))).ConfigureAwait(false);
        return [.. all.Where(p => p is not null).Select(p => p!.Value)];
    }

    private static async Task<(string, Playing, Dictionary<string, VariantValue>)?> ReadAsync(DBusConnection bus, string name, bool takesStopped)
    {
        try
        {
            var about = PropertiesAsync(bus, name, "org.mpris.MediaPlayer2");
            var player = PropertiesAsync(bus, name, "org.mpris.MediaPlayer2.Player");

            // One that hangs doesn't hold up the others.
            await Task.WhenAll(about, player).WaitAsync(_patience).ConfigureAwait(false);
            var its = (await about.ConfigureAwait(false)).GetValueOrDefault("Identity") is { Type: VariantValueType.String } identity ? identity.GetString().Trim() : "";
            var all = await player.ConfigureAwait(false);
            return Read(its.Length > 0 ? its : name[Prefix.Length..].Split('.')[0], all, takesStopped) is { } playing ? (name, playing, all) : null;
        }
        catch (Exception e) when (e is DBusExceptionBase or TimeoutException or InvalidOperationException)
        {
            // It was closed just now, or answers in a way of its own.
            return null;
        }
    }

    private static Task<Dictionary<string, VariantValue>> PropertiesAsync(DBusConnection bus, string name, string of)
    {
        MessageBuffer Message()
        {
            using var writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(destination: name, path: "/org/mpris/MediaPlayer2", @interface: "org.freedesktop.DBus.Properties", member: "GetAll", signature: "s");
            writer.WriteString(of);
            return writer.CreateMessage();
        }

        return bus.CallMethodAsync(Message(), static (message, _) => message.GetBodyReader().ReadDictionaryOfStringToVariantValue(), null);
    }

    private static Playing? Read(string player, Dictionary<string, VariantValue> its, bool takesStopped)
    {
        var state = Text(its, "PlaybackStatus");
        if (state is not ("Playing" or "Paused") && !(takesStopped && state == "Stopped"))
        {
            return null;
        }

        var about = its.GetValueOrDefault("Metadata") is { Type: VariantValueType.Dictionary } all ? all.GetDictionary<string, VariantValue>() : [];
        var address = Text(about, "xesam:url");
        var title = Text(about, "xesam:title");
        var ofFile = Uri.TryCreate(address, UriKind.Absolute, out var where) && where.IsFile ? FileNames.Read(Path.GetFileName(where.LocalPath)) : ("", "");
        var isFileName = title.Length == 0 ? ofFile.Item1.Length > 0 : WebAddresses.Clean(address).Length == 0 && FileNames.IsOne(title);
        if (title.Length == 0)
        {
            title = ofFile.Item1;
        }

        var length = Time(about, "mpris:length");
        var position = Time(its, "Position");
        var artist = Text(about, "xesam:artist");
        return new(title, player)
        {
            IsFileName = isFileName,
            Artist = artist.Length > 0 ? artist : Text(about, "xesam:albumArtist"),
            Album = Text(about, "xesam:album"),
            AlbumArtist = Text(about, "xesam:albumArtist"),
            Composer = Text(about, "xesam:composer"),
            Genre = Text(about, "xesam:genre"),
            Number = (int)Number(about, "xesam:trackNumber"),
            Disc = (int)Number(about, "xesam:discNumber"),
            Year = Text(about, "xesam:contentCreated") is { Length: >= 4 } made && int.TryParse(made.AsSpan(0, 4), CultureInfo.InvariantCulture, out var year) ? year : 0,
            Address = WebAddresses.Clean(address),
            Site = WebSites.OfAddress(address),
            File = where is { IsFile: true } ? where.LocalPath : "",
            Volume = its.ContainsKey("Volume") ? (int)Math.Round(Number(its, "Volume") * 100) : null,
            Type = ofFile.Item2,
            Length = length,
            Position = length > TimeSpan.Zero && position > length ? length : position,
            Speed = Number(its, "Rate") is > 0 and var rate ? rate : 1,
            IsPlaying = state == "Playing",
            IsShuffled = its.GetValueOrDefault("Shuffle") is { Type: VariantValueType.Bool } shuffle && shuffle.GetBool(),
            Repeat = Text(its, "LoopStatus") switch { "Track" => "repeat track", "Playlist" => "repeat all", _ => "" },
        };
    }

    /// <summary>One text, or several such as artists, whichever a player sends.</summary>
    private static string Text(Dictionary<string, VariantValue> of, string name) => of.GetValueOrDefault(name) switch
    {
        { Type: VariantValueType.String } text => text.GetString().Trim(),
        { Type: VariantValueType.Array, ItemType: VariantValueType.String } texts => string.Join(", ", texts.GetArray<string>().Select(t => t.Trim()).Where(t => t.Length > 0)),
        _ => "",
    };

    /// <summary>Players don't agree which kind of number to send.</summary>
    private static double Number(Dictionary<string, VariantValue> of, string name) => of.GetValueOrDefault(name) switch
    {
        { Type: VariantValueType.Int32 } number => number.GetInt32(),
        { Type: VariantValueType.UInt32 } number => number.GetUInt32(),
        { Type: VariantValueType.Int64 } number => number.GetInt64(),
        { Type: VariantValueType.UInt64 } number => number.GetUInt64(),
        { Type: VariantValueType.Double } number => number.GetDouble(),
        { Type: VariantValueType.String } text => double.TryParse(text.GetString(), CultureInfo.InvariantCulture, out var number) ? number : 0,
        _ => 0,
    };

    /// <summary>In microseconds. A live program can have the largest number there is as its length, which is none.</summary>
    private static TimeSpan Time(Dictionary<string, VariantValue> of, string name) =>
        Number(of, name) is > 0 and < 3e13 and var time ? TimeSpan.FromMicroseconds(time) : TimeSpan.Zero;
}
