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

using System.Globalization;

namespace NowPlaying;

/// <summary>Writes what is asked of a program as the system's own library reads it.</summary>
internal static class MacWords
{
    /// <summary>
    /// A thing of a program, from the inside out: pnam/pTrk is the name of the current track, and
    /// URL /CrTb:all/cwin:1 the address of every tab of the first window. Each part is a code of four letters.
    /// </summary>
    public static string Of(string what)
    {
        var from = "'null'()";
        foreach (var part in what.Split('/').Reverse())
        {
            var (code, which) = (part[..4], part.Length > 4 ? part[5..] : null);
            from = which is null ? $"'obj '{{form:'prop', want:type('prop'), seld:type('{code}'), from:{from}}}"
                : $"'obj '{{form:'indx', want:type('{code}'), seld:{(which == "all" ? "abso('all ')" : which)}, from:{from}}}";
        }

        return from;
    }

    /// <summary>A value to change something to.</summary>
    public static string Value(object value) => value switch
    {
        bool isOn => isOn ? "'true'($01$)" : "'fals'($00$)",
        double number => $"'doub'(${Convert.ToHexString(BitConverter.GetBytes(number))}$)",
        MacCode code => $"'{code.Text}'",
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        _ => throw new ArgumentException("It can't be written.", nameof(value)),
    };
}
