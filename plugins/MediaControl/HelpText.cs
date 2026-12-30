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

namespace MediaControl;

/// <summary>What /help MediaControl and /help for its commands and settings tell besides what AppleCat knows.</summary>
internal static class HelpText
{
    public const string All = """
        What you do with it is only told to you. A player decides what other programs can do with it, and you hear when it doesn't let them.
        - `/media toggle`: plays or pauses
        - `/media next`: goes to the next track
        - `/bind Ctrl+Shift+F9 /media toggle`: plays and pauses with a key, while you are in AppleCat
        - `/media`: tells what plays, how far it is and how loud
        See: NowPlaying, bind

        ## /media
        - `/media play`: plays, and pause, toggle, stop, next and prev do what they say
        - `/media forward`: goes on by some seconds, and back goes back. `/media back 1:00` goes back a minute
        - `/media seek 2:30`: goes to that time, and `/media seek 50%` to the middle
        - `/media volume 40`: sets how loud the player is. up, down and +5 work too. Up stops at 100% and leaves a higher volume alone
        - `/media mute`: turns its sound off, and on again
        - `/media unmute`: turns its sound back on
        - `/media repeat all`: repeats everything. The others are track and off. Winamp and WACUP have only all and off
        - `/media speed 1.5`: plays faster, where the player can do that. On the Mac, Apple Music and Spotify have no speed control
        - `/media list`: lists the players that are open. When several have the same name, use the number shown, as in `/media use Chrome 2` or `/media pause -player "Chrome 2"`
        - `/media use VLC`: always controls VLC, and `/media use auto` whichever plays
        - `/media next -player VLC`: does something with VLC only this time

        ## player
        - `/set MediaControl.player Spotify`: always controls Spotify
        - `/set -clear MediaControl.player`: whichever plays

        ## ignored_players
        - `/set MediaControl.ignored_players {windows linux:Brave, Edge}{mac:VLC}`: never controls {windows linux:those}{mac:it}
        """;
}
