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

using System.Text.RegularExpressions;

namespace NowPlaying;

/// <summary>Formats to choose from, for a system that can't tell everything that they have.</summary>
internal static partial class Formats
{
    /// <summary>A format without the parts in brackets that have one of these variables.</summary>
    public static string Without(string format, IReadOnlySet<string> variables) =>
        Part().Replace(format, part => Variable().Matches(part.Value).Any(v => variables.Contains(v.Groups[1].Value)) ? "" : part.Value);

    [GeneratedRegex(@"\[[^\[\]]*\]")]
    private static partial Regex Part();

    [GeneratedRegex(@"\$(\w+)")]
    private static partial Regex Variable();
}
