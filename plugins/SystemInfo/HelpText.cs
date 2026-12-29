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

namespace SystemInfo;

/// <summary>What /help SystemInfo and /help for its commands and settings tell besides what AppleCat knows.</summary>
internal static class HelpText
{
    public const string All = """
        What you say about your computer is up to you. The parts that could tell something about you, such as your screen reader or the name of the computer, are marked in /sysinfo list, and none of them is in what it says at first.
        - `/sysinfo -me`: tells only you, so that you can see what others would get
        - `/sysinfo cpu memory`: tells only those parts
        - `/sysinfo list`: shows you every part with its name and what it is now
        - `/set -preset SystemInfo.format`: lists texts for /sysinfo to say, with what each says now
        - `/set SystemInfo.format $os[, $cpu][, $memory of memory][, up $uptime]`: a text of your own
        - `/ctcpreplies VERSION AppleCat on $sysinfo.os`: uses a variable in what your program answers
        See: variables, ctcpreplies

        ## /sysinfo
        - `/sysinfo`: tells this channel or chat about your computer
        - `/sysinfo -me`: tells only you
        - `/sysinfo cpu`: tells one part. Several work too, such as `/sysinfo cpu gpu memory`
        - `/sysinfo list`: shows you every part
        - `/sysinfo settings`: {desktop:opens its settings}{terminal:tells where its settings are}

        ## /netstats
        - `/netstats`: tells how much the network received and sent since the computer was started
        - `/netstats applecat`: tells how much of it was IRC
        - `/netstats -me`: tells only you

        ## /appstats
        - `/appstats`: tells how long AppleCat has been open, and the memory and processor time that it used
        - `/appstats -me`: tells only you

        ## /diskspace
        - `/diskspace`: tells how much is free on each drive
        - `/diskspace -me`: tells only you

        ## /sysmem
        - `/sysmem`: tells how much of the memory is in use
        - `/sysmem -me`: tells only you

        ## /screens
        - `/screens`: tells how large your screens are
        - `/screens -me`: tells only you

        {windows linux:## /apps
        Everyone in the channel sees what you have open, so look at it with -me first.
        - `/apps -me`: shows only you which programs are open
        - `/apps`: tells this channel or chat}

        ## format
        /sysinfo list has the name of every part, which is its variable with a $ in front.
        - `/set SystemInfo.format /me has $os on $cpu[ with $memory]`: as an action
        - `/set SystemInfo.format $os $version, up $uptime`: only a few parts
        - `/set -default SystemInfo.format`: as it came
        """;
}
