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

namespace FileServers;

/// <summary>What /help FileServers and /help for its commands and settings tell besides what AppleCat knows.</summary>
internal static class HelpText
{
    public const string All = """
        It collects what bots offer in your channels, and asks for one file after another. AppleCat takes files that you asked for without asking you again, when they come from that bot and have that name. FileServers.accept turns that off.
        - `/packs cat song`: lists the files with both words in their name
        - `/packs get Bot 3, 5-8`: asks Bot for those packs
        - `/packs quiet`: keeps the offers in this channel from being read out
        See: upload, file

        ## /packs
        - `/packs`: lists up to 2000 offers. Find looks through those shown
        - `/packs cat song`: looks for both words in all offers
        - `/packs get Bot 3, 5-8`: asks for packs by their number
        - `/packs list Bot`: asks Bot for the list of all its files
        - `/packs read {windows:C:\Users\ann\list.txt}{linux:/home/ann/list.txt}{mac:/Users/ann/list.txt} from Bot`: adds a list that you have
        - `/packs wanted`: shows what you are waiting for. FileServers.patience says how many minutes to wait for a network, channel or bot to come back
        - `/packs stop`: gives up on all of it
        - `/packs quiet`: turns the reading of offers in this channel off, or on again
        """;
}
