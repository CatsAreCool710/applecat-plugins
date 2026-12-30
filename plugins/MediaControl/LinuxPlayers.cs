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

using System.Collections.Concurrent;
using NowPlaying;
using Tmds.DBus.Protocol;

namespace MediaControl;

/// <summary>The players that are open, which on Linux nearly all take the same commands over D-Bus. Those of a Mac have a part of their own.</summary>
internal static class Players
{
    private static MacControls? _mac;

    /// <summary>Gets ready for as long as the plugin runs.</summary>
    public static void Start() => _mac = OperatingSystem.IsMacOS() ? new() : null;

    public static void Stop()
    {
        _mac?.Dispose();
        _mac = null;
    }

    /// <summary>Why the players that are open, or the one with this name, can't be controlled. Empty when nothing is in the way.</summary>
    public static string WhyNot(string name) => _mac?.WhyNot(name) ?? "";

    public static Task<IReadOnlyList<IPlayer>> FindAsync() => _mac?.FindAsync() ?? FindAsync(DBusAddress.Session);

    internal static async Task<IReadOnlyList<IPlayer>> FindAsync(string? address) =>
        [.. (await LinuxBus.FindAsync(address, takesStopped: true).ConfigureAwait(false)).Select(p => new BusPlayer(address!, p.Name, p.Its, p.All))];

    private sealed class BusPlayer(string address, string name, Playing now, Dictionary<string, VariantValue> its) : IPlayer
    {
        private const string Path = "/org/mpris/MediaPlayer2";
        private const string Player = "org.mpris.MediaPlayer2.Player";

        /// <summary>There is no muting, so the volume from before is kept until the sound is back on.</summary>
        private static readonly ConcurrentDictionary<string, int> _before = [];

        public object Id => name;

        public Playing Now => now;

        public bool IsMuted => now.Volume == 0;

        private bool Is(string what) => its.GetValueOrDefault(what) is { Type: VariantValueType.Bool } value && value.GetBool();

        public bool Can(Deed deed) => deed switch
        {
            Deed.Play => Is("CanPlay"),
            Deed.Pause => Is("CanPause"),
            Deed.Next => Is("CanGoNext"),
            Deed.Previous => Is("CanGoPrevious"),
            Deed.Seek => Is("CanSeek"),
            Deed.Shuffle => its.ContainsKey("Shuffle"),
            Deed.Repeat => its.ContainsKey("LoopStatus"),
            Deed.Speed => its.ContainsKey("MaximumRate") && its["MaximumRate"].Type == VariantValueType.Double && its["MaximumRate"].GetDouble() > 1,
            Deed.Volume or Deed.Mute => now.Volume is not null,
            _ => true,
        };

        public async Task<bool> DoAsync(Order order)
        {
            try
            {
                using var bus = new DBusConnection(address);
                await bus.ConnectAsync().ConfigureAwait(false);
                await bus.CallMethodAsync(Write(bus, order)).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
                return true;
            }
            catch (Exception e) when (e is DBusExceptionBase or TimeoutException)
            {
                // It was closed just now, or refuses.
                return false;
            }
        }

        private MessageBuffer Write(DBusConnection bus, Order order)
        {
            switch (order.Deed)
            {
                case Deed.Volume:
                    _before.TryRemove(name, out _);
                    return Set(bus, "Volume", order.Volume / 100.0);
                case Deed.Mute:
                    if (order.IsOn)
                    {
                        _before[name] = now.Volume ?? 100;
                    }

                    return Set(bus, "Volume", order.IsOn ? 0 : _before.TryRemove(name, out var before) ? before / 100.0 : 0.5);
                case Deed.Shuffle:
                    return Set(bus, "Shuffle", order.IsOn);
                case Deed.Repeat:
                    return Set(bus, "LoopStatus", order.Repeat switch { "track" => "Track", "all" => "Playlist", _ => "None" });
                case Deed.Speed:
                    return Set(bus, "Rate", order.Speed);
                case Deed.Seek:
                    return Seek(bus, order.Time);
                default:
                    using (var writer = bus.GetMessageWriter())
                    {
                        writer.WriteMethodCallHeader(destination: name, path: Path, @interface: Player, member: order.Deed.ToString());
                        return writer.CreateMessage();
                    }
            }
        }

        private MessageBuffer Seek(DBusConnection bus, TimeSpan to)
        {
            var about = its.GetValueOrDefault("Metadata") is { Type: VariantValueType.Dictionary } all ? all.GetDictionary<string, VariantValue>() : [];
            using var writer = bus.GetMessageWriter();
            if (about.GetValueOrDefault("mpris:trackid") is { Type: VariantValueType.ObjectPath } track)
            {
                // It names the track, so that it doesn't happen to the next one.
                writer.WriteMethodCallHeader(destination: name, path: Path, @interface: Player, member: "SetPosition", signature: "ox");
                writer.WriteObjectPath(track.GetObjectPathAsString());
                writer.WriteInt64((long)to.TotalMicroseconds);
            }
            else
            {
                writer.WriteMethodCallHeader(destination: name, path: Path, @interface: Player, member: "Seek", signature: "x");
                writer.WriteInt64((long)(to - now.Position).TotalMicroseconds);
            }

            return writer.CreateMessage();
        }

        private MessageBuffer Set(DBusConnection bus, string what, VariantValue value)
        {
            using var writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(destination: name, path: Path, @interface: "org.freedesktop.DBus.Properties", member: "Set", signature: "ssv");
            writer.WriteString(Player);
            writer.WriteString(what);
            writer.WriteVariant(value);
            return writer.CreateMessage();
        }
    }
}
