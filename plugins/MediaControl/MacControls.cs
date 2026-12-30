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

namespace MediaControl;

/// <summary>The players of a Mac that take commands from other programs.</summary>
internal sealed class MacControls : IDisposable
{
    /// <summary>Everything goes on meanwhile, so a busy player gets longer than in Now playing.</summary>
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(1);

    private readonly IMacPrograms _programs;
    private readonly MacPlayers _players;
    private readonly MacNews? _news;

    public MacControls()
    {
        (_programs, _news) = (new MacPrograms(), new());
        _players = new(_programs, p => _news.Last(p.Name, _programs.StartedAt(p)));
    }

    /// <summary>For tests, which have players of their own.</summary>
    internal MacControls(IMacPrograms programs) => (_programs, _players) = (programs, new(programs, static _ => null));

    /// <summary>Each of these questions comes from a command, so macOS may ask the user first.</summary>
    public async Task<IReadOnlyList<IPlayer>> FindAsync()
    {
        await _players.AllowAsync().ConfigureAwait(false);
        return [.. (await _players.FindAsync(takesStopped: true, _patience).ConfigureAwait(false))
            .Where(p => _programs.ConsentOf(p.Program, asks: false) == MacConsent.Given).Select(p => new Player(_programs, p))];
    }

    public string WhyNot(string name) => _players.WhyNot(name);

    public void Dispose() => _news?.Dispose();

    private sealed class Player(IMacPrograms programs, MacPlayer player) : IPlayer
    {
        /// <summary>Spotify has no muting, so the volume from before is kept until the sound is back on.</summary>
        private static readonly ConcurrentDictionary<string, int> _before = [];

        /// <summary>The document in front, which is what QuickTime Player plays.</summary>
        private const string Front = "docu:1";

        private string Name => player.Program.Name;

        public object Id => player.Program.Id;

        public Playing Now => player.Its;

        public bool IsMuted => player.IsMuted;

        public bool Can(Deed deed) => (Name, deed) switch
        {
            ("Spotify", Deed.Stop) => false,
            ("QuickTime Player", _) when Now.Title.Length == 0 => false,
            ("QuickTime Player", Deed.Next or Deed.Previous) => false,
            ("QuickTime Player", Deed.Speed) => Now.IsPlaying,
            (_, Deed.Speed) => false,
            ("TV" or "VLC" or "QuickTime Player", Deed.Shuffle) => false,
            ("TV" or "VLC", Deed.Repeat) => false,
            (_, Deed.Volume or Deed.Mute) => Now.Volume is not null,
            (_, Deed.Seek) => Now.Title.Length > 0,
            _ => true,
        };

        /// <summary>Spotify lets others repeat all or nothing. QuickTime Player has one video at a time.</summary>
        public IReadOnlyList<string> Repeats => Name switch { "Spotify" => ["off", "all"], "QuickTime Player" => ["off", "track"], _ => IPlayer.AllRepeats };

        public Task<bool> DoAsync(Order order) => Task.Run(() => Name switch
        {
            "Spotify" => Spotify(order),
            "VLC" => Vlc(order),
            "QuickTime Player" => QuickTime(order),
            _ => Apple(order),
        });

        private bool Tell(string deed, string with = "") => programs.Tell(player.Program, deed, with);

        private bool Change(string what, object to) => programs.Change(player.Program, what, to);

        /// <summary>Music and TV.</summary>
        private bool Apple(Order order) => order.Deed switch
        {
            Deed.Play => Tell("hookPlay"),
            Deed.Pause => Tell("hookPaus"),
            Deed.Stop => Tell("hookStop"),
            Deed.Next => Tell("hookNext"),
            Deed.Previous => Tell("hookPrev"),
            Deed.Seek => Change("pPos", order.Time.TotalSeconds),
            Deed.Volume => Change("pVol", order.Volume),
            Deed.Mute => Change("pMut", order.IsOn),
            Deed.Shuffle => Change("pShE", order.IsOn),
            Deed.Repeat => Change("pRpt", new MacCode(order.Repeat switch { "track" => "kRp1", "all" => "kAll", _ => "kRpO" })),
            _ => false,
        };

        private bool Spotify(Order order)
        {
            switch (order.Deed)
            {
                case Deed.Play:
                    return Tell("spfyPlay");
                case Deed.Pause:
                    return Tell("spfyPaus");
                case Deed.Next:
                    return Tell("spfyNext");
                case Deed.Previous:
                    return Tell("spfyPrev");
                case Deed.Seek:
                    return Change("pPos", order.Time.TotalSeconds);
                case Deed.Volume:
                    _before.TryRemove(Name, out _);
                    return Change("pVol", order.Volume);
                case Deed.Mute:
                    if (order.IsOn)
                    {
                        _before[Name] = Now.Volume ?? 100;
                    }

                    return Change("pVol", order.IsOn ? 0 : _before.TryRemove(Name, out var before) ? before : 50);
                case Deed.Shuffle:
                    return Change("pShu", order.IsOn);
                case Deed.Repeat:
                    return Change("pRep", order.Repeat == "all");
                default:
                    return false;
            }
        }

        private bool Vlc(Order order) => order.Deed switch
        {
            // One command goes from the one to the other, and which it is was looked up before.
            Deed.Play or Deed.Pause => Tell("VLC#VLC1"),
            Deed.Stop => Tell("VLC#VLC2"),
            Deed.Previous => Tell("VLC#VLC3"),
            Deed.Next => Tell("VLC#VLC4"),
            Deed.Mute => Tell("VLC#VLC6"),
            Deed.Seek => Change("AACT", (int)order.Time.TotalSeconds),
            Deed.Volume => Change("AAAV", (int)Math.Round(order.Volume * MacPlayers.VlcFull / 100)),
            _ => false,
        };

        private bool QuickTime(Order order) => order.Deed switch
        {
            Deed.Play => Tell("MVWRplay", Front),
            Deed.Pause => Tell("MVWRpaus", Front),
            Deed.Stop => Tell("MVWRstop", Front),
            Deed.Seek => Change("time/" + Front, order.Time.TotalSeconds),
            Deed.Volume => Change("volu/" + Front, order.Volume / 100.0),
            Deed.Mute => Change("mute/" + Front, order.IsOn),
            Deed.Repeat => Change("loop/" + Front, order.Repeat != "off"),
            Deed.Speed => Change("rate/" + Front, order.Speed),
            _ => false,
        };
    }
}
