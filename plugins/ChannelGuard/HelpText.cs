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

namespace ChannelGuard;

/// <summary>What /help ChannelGuard and /help for its commands and settings tell besides what AppleCat knows.</summary>
internal static class HelpText
{
    public const string All = """
        It works by itself in channels where you are an operator, and everything is off until you turn it on for a channel. Its limits and what happens hold for every channel that is protected.
        Operators are always left alone, and people with voice unless you change that.
        - `/protect on`: protects this channel from floods, repeats, capitals and unwanted words
        - `/set ChannelGuard.flood_lines 8`: 8 messages within the time in ChannelGuard.flood_seconds are a flood
        - `/set ChannelGuard.second ban`: kicks and bans at the second time already
        - `/chanset ChannelGuard.words badword; other*`: words that aren't wanted in this channel only
        - `/autovoice add ann`: gives ann voice whenever ann joins
        See: ban, kick, chanset

        ## /protect
        - `/protect`: says whether this channel is protected
        - `/protect on`: protects it, and `/protect off` ends that
        - `/protect settings`: {desktop:opens its settings}{terminal:tells where its settings are}

        ## /modelock
        When someone keeps changing the modes back, it stops after a while and tells you. Type the same again to go on.
        - `/modelock +nt-s`: keeps n and t on, and s off
        - `/modelock`: tells which modes are kept
        - `/modelock off`: ends it

        ## /autoop
        People are known by their account or by a mask with a host, never by their nick alone, since anyone can take that.
        - `/autoop`: lists who gets op here
        - `/autoop add ann`: gives op to the account of ann whenever ann joins
        - `/autoop add *!*@example.org`: gives it to everyone with that host
        - `/autoop remove ann`: ends it

        ## /autovoice
        - `/autovoice`: lists who gets voice here
        - `/autovoice add ann`: gives voice to the account of ann whenever ann joins
        - `/autovoice add *`: gives it to everyone who joins
        - `/autovoice remove ann`: ends it

        ## /clones
        - `/clones`: lists people in this channel who have the same address

        ## /find_clones
        The same as /clones, for when a script has a command /clones too.
        - `/find_clones`: lists people in this channel who have the same address

        ## all_words
        A * at an end of a word stands for anything.
        - `/set ChannelGuard.all_words badword; other*`: badword, and everything that begins with other

        ## words
        - `/chanset ChannelGuard.words badword; other*`: badword, and everything that begins with other

        ## ops
        - `/chanset ChannelGuard.ops ann; *!*@example.org`: the account ann, and everyone with that host

        ## voices
        - `/chanset ChannelGuard.voices ann; bob`: the accounts ann and bob

        ## mode_lock
        - `/chanset ChannelGuard.mode_lock +nt-s`: keeps n and t on, and s off
        """;
}
