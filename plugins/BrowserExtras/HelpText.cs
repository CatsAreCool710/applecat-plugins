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

namespace BrowserExtras;

/// <summary>What /help BrowserExtras and /help for its commands and settings tell besides what AppleCat knows.</summary>
internal static class HelpText
{
    public const string All = """
        It only tells what is in your browsers when you ask for it. Pages in private windows are never told, and neither are those of your own network{windows: whose address is known}. {mac:macOS asks you once for each browser whether AppleCat may ask it.}
        No program can know every site, so look with -me before you tell others about a page that you are logged in to.
        - `/www -me`: tells only you which page is open
        - `/www`: tells this channel or chat
        - `/pages cat`: lists your open tabs with cat in their title, to tell others about one or copy its link
        - `/set -preset BrowserExtras.format`: lists texts for /www to say, with what each says now
        - `/set BrowserExtras.format Look at this: $title[ $link]`: a text of your own
        See: NowPlaying, variables

        ## /www
        - `/www`: tells this channel or chat the page of the browser that you used last
        - `/www -me`: tells only you
        - `/www {windows:firefox}{mac:brave}`: takes the page of that browser
        - `/www link`: tells only the link. title, site, browser and tabs work too

        ## /pages
        - `/pages`: lists the open tabs, only for you
        - `/pages cat`: only those with cat in their title
        - `/pages all -me`: shows you what /pages all would tell
        - `/pages all`: tells this channel or chat your open pages

        ## /browsers
        - `/browsers`: tells which browsers are open, with how many tabs
        - `/browsers -me`: tells only you

        ## format
        - `/set BrowserExtras.format /me is reading $title[ $link]`: without the browser
        - `/set BrowserExtras.format $title[ $link]`: as a message
        - `/set -default BrowserExtras.format`: as it came

        ## ignored_browsers
        - `/set BrowserExtras.ignored_browsers Edge`: never tells what Edge has open
        """;
}
