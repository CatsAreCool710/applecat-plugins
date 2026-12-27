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

using AppleCat.Irc.Protocol;
using AppleCat.Irc.Session;

namespace ChannelGuard;

/// <summary>
/// Lists of people that are given op or voice. Someone is known by their account, which only they can
/// log in to, or by a mask with a host. A nick alone is never enough, since anyone can take it.
/// </summary>
internal static class People
{
    public static IReadOnlyList<string> Read(string list) => list.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Alone in the list of those with voice: whoever joins.</summary>
    public const string Everyone = "*";

    public static bool HasEveryone(string list) => Read(list).Contains(Everyone);

    /// <summary>The entries that are names of accounts.</summary>
    public static HashSet<string> Accounts(string list) => Read(list).Where(e => !e.AsSpan().ContainsAny("!@*?")).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static string? WhyNotVoice(string list) => Read(list).Where(e => e != Everyone).Select(WhyNotOne).FirstOrDefault(w => w is not null);

    public static string? WhyNot(string list) => Read(list).Select(WhyNotOne).FirstOrDefault(w => w is not null);

    private static string? WhyNotOne(string entry)
    {
        if (!entry.AsSpan().ContainsAny("!@*?"))
        {
            return null;
        }

        var host = entry[(entry.IndexOf('@', StringComparison.Ordinal) + 1)..];
        return !entry.Contains('@', StringComparison.Ordinal) || host.All(c => c is '*' or '?' or '.')
            ? $"{entry} would fit anyone who takes the nick. Use an account, or a mask with a host such as *!*@example.org" : null;
    }

    public static bool Has(string list, UserInfo user, CaseMapping mapping) => Read(list).Any(entry => entry.AsSpan().ContainsAny("!@*?")
        ? user is { Host.Length: > 0 } && WhyNotOne(entry) is null && IrcMask.IsMatch(entry.Contains('!', StringComparison.Ordinal) ? entry : "*!" + entry, $"{user.Nick}!{user.User}@{user.Host}", mapping)
        : user.Account is { Length: > 0 } account && account.Equals(entry, StringComparison.OrdinalIgnoreCase));
}
