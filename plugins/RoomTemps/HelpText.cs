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

namespace RoomTemps;

/// <summary>What /help RoomTemps and /help for its commands and settings tell besides what AppleCat knows.</summary>
internal static class HelpText
{
    public const string All = """
        It needs an API key of your Sensibo account, which is free. /roomtemp signin gets it. Keep the key to yourself: whoever has it can control your air conditioners.
        - `/roomtemp signin`: opens the page where you get a key, and asks you for it
        - `/roomtemp -me`: tells only you how warm your rooms are
        - `/roomtemp bedroom`: tells this channel or chat about one room
        - `/set -preset RoomTemps.format`: lists texts for /roomtemp to say, with what each says now
        - `/set RoomTemps.format /me has $temps at home`: a text of your own
        See: variables

        ## /roomtemp
        - `/roomtemp`: tells this channel or chat how warm your rooms are
        - `/roomtemp -me`: tells only you
        - `/roomtemp bed`: is about the bedroom. A part of its name is enough
        - `/roomtemp list`: shows only you all that is known about every room
        - `/roomtemp auto on`: announces it here from time to time, and `/roomtemp auto off` ends that
        - `/roomtemp auto list`: says where that is on
        - `/roomtemp signout`: deletes the key from this computer

        ## format
        What your air conditioner is set to can show others whether you are at home. It is only told when it is in this text.
        - `/set RoomTemps.format /me has $temps`: only the temperatures
        - `/set RoomTemps.format $rooms`: every room as RoomTemps.room_format says
        - `/set -default RoomTemps.format`: as it came

        ## room_format
        It only counts where the text of /roomtemp has $rooms in it.
        - `/set RoomTemps.room_format $room: $temp[, $humidity humidity]`: with the humidity, where it is known

        ## between
        - `/set RoomTemps.between |`: has | between the rooms

        ## hidden
        - `/set RoomTemps.hidden Bedroom, Office`: never tells others about those

        ## announce_every
        It is only for where announcing is on.
        """;
}
