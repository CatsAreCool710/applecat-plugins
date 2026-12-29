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

namespace NowPlaying;

/// <summary>What /help NowPlaying and /help for its commands and settings tell besides what AppleCat knows.</summary>
internal static class HelpText
{
    public const string All = """
        It asks the players and browsers on this computer what they play. Nothing is asked of any website. {mac:macOS asks you once for each player whether AppleCat may do that, when you first use /np.}
        A track is only announced by itself once it has played for a while, and not too often. NowPlaying.announce_after and NowPlaying.announce_every say how long and how often.
        - `/np`: tells this channel or chat what is playing
        - `/np -me`: tells only you, so that you can try it out
        - `/set -preset NowPlaying.format`: lists texts for /np to say, with what each says now
        - `/set NowPlaying.format /me is listening to $artist, $title[ from $album]`: a text of your own, without the album when it isn't known
        - `/chanset NowPlaying.announce on`: announces each new track in this channel or chat, as /np auto on does
        - `/alias song /say I like $np.title by $np.artist`: uses its variables in an alias
        See: MediaControl, alias, variables

        ## /np
        {windows mac:$link is the page of a browser that plays something, when AppleCat is sure which one it is.}
        - `/np`: tells this channel or chat what is playing
        - `/np -me`: tells only you
        - `/np auto on`: tells each new track here by itself, and `/np auto off` ends that
        - `/np auto list`: says where that is on
        - `/np all`: tells every place where it is on
        - `/np list`: shows what every player has open
        - `/np settings`: {desktop:opens its settings}{terminal:tells where its settings are}

        ## /nowplaying
        The same as /np, for when another script has a command /np too.
        - `/nowplaying -me`: tells only you what is playing

        ## format
        It begins as /me is listening to, with the track and the site or player.
        - `/set NowPlaying.format /me is listening to $track[ from $album][ on $playedon]`: with the album, and where it plays
        - `/set NowPlaying.format /me is listening to $track[ $link]`: with its link, when there is one
        - `/set NowPlaying.format Now playing: $title by $artist[ ($progress)]`: as a message, with how far it is
        - `/set -default NowPlaying.format`: as it came

        ## video_format
        It is for films and shows, on sites such as Netflix and Disney+ and in video files.
        - `/set NowPlaying.video_format /me is watching $title[ on $playedon]`: only the title and where
        - `/set -clear NowPlaying.video_format`: the same text as for music

        ## watched_sites
        - `/set NowPlaying.watched_sites YouTube`: says watching for YouTube too, where it says listening at first

        ## preferred_players
        - `/set NowPlaying.preferred_players Spotify, VLC`: takes Spotify when it plays, and VLC before any other

        ## ignored_players
        - `/set NowPlaying.ignored_players Brave, Edge`: never tells what those play

        ## ignored_titles
        - `/set NowPlaying.ignored_titles Advertisement; *podcast*`: leaves out advertisements, and everything with podcast in its title

        ## file_names
        The name of a file can say more than you want. /np tells it either way, since you asked for that.
        """;
}
