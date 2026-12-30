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

using NowPlaying;

namespace MediaControl;

/// <summary>What a player can be told to do.</summary>
internal enum Deed
{
    Play,
    Pause,
    Stop,
    Next,
    Previous,
    Seek,
    Volume,
    Mute,
    Shuffle,
    Repeat,
    Speed,
}

/// <summary>One of those, with what it takes.</summary>
internal sealed record Order(Deed Deed)
{
    /// <summary>Where to go in what plays.</summary>
    public TimeSpan Time { get; init; }

    /// <summary>How loud, in percent.</summary>
    public int Volume { get; init; }

    /// <summary>For <see cref="Deed.Mute"/> and <see cref="Deed.Shuffle"/>.</summary>
    public bool IsOn { get; init; }

    /// <summary>"off", "track" or "all".</summary>
    public string Repeat { get; init; } = "off";

    public double Speed { get; init; } = 1;
}

/// <summary>A player that is open, as it was when it was asked. Its volume is its own, not that of the computer.</summary>
internal interface IPlayer
{
    /// <summary>Stays the same while this player is open, even if another has its name.</summary>
    object Id { get; }

    Playing Now { get; }

    bool IsMuted { get; }

    /// <summary>Whether it lets other programs do this now.</summary>
    bool Can(Deed deed);

    /// <summary>The ways to repeat that it has, in the order that they follow each other: off, all and track, or fewer.</summary>
    IReadOnlyList<string> Repeats => AllRepeats;

    static readonly IReadOnlyList<string> AllRepeats = ["off", "all", "track"];

    /// <summary>Does it. False when the player refused.</summary>
    Task<bool> DoAsync(Order order);
}
