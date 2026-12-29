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

namespace AiUsage;

/// <summary>What /help AiUsage and /help for its commands and settings tell besides what AppleCat knows.</summary>
internal static class HelpText
{
    public const string All = """
        It is about the AI app that is open, Codex or Claude Code, or the one that you used last. When neither is open, only you are told so. It never starts one, and it reads only the numbers that they keep on this computer.
        - `/aiusage -me`: tells only you, so that you can see what others would get
        - `/aiusage context answers`: tells only those parts
        - `/aiusage parts`: shows you every part with its name and what it is now
        - `/set -preset AiUsage.format`: lists texts for /aiusage to say, with what each says now
        - `/set AiUsage.format /me has used $usage[ with $model]`: a text of your own
        - `/set AiUsage.warn_at 80`: tells you when you have used 80 percent of a limit
        See: variables

        ## /aiusage
        - `/aiusage`: tells this channel or chat how much you have used
        - `/aiusage claude`: is about Claude Code, and codex about Codex
        - `/aiusage claude context`: tells one part of it
        - `/aiusage list`: shows you every AI app that you used in the last 7 days
        - `/aiusage auto on`: announces it here while you work, and `/aiusage auto off` ends that
        - `/aiusage auto list`: says where that is on
        - `/aiusage settings`: opens its settings

        ## format
        /aiusage parts has the name of every part, which is its variable with a $ in front.
        - `/set AiUsage.format /me has $left left, and used $tokens tokens today`: what is left, and the work of today
        - `/set -default AiUsage.format`: as it came
        """;
}
