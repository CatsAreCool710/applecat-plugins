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

using System.Collections.Concurrent;

namespace NowPlaying;

/// <summary>
/// The page that plays something. Windows isn't told it, so it is looked for among the tabs of the
/// browser, by its title or because the browser says that it makes a sound.
/// </summary>
internal static class WindowsBrowsers
{
    /// <summary>What was found before, for when another tab is shown while it plays on.</summary>
    private static readonly ConcurrentDictionary<(string Player, string Track), string> _addresses = new();
    private static readonly ConcurrentDictionary<(string Player, string Track), string> _sites = new();

    /// <summary>The address, or nothing when it can't be known. Only the tab that a window shows tells it.</summary>
    public static string AddressOf(Playing playing) => Once(_addresses, playing, static p =>
    {
        // When one that keeps no history has the same title, it can be that one that plays.
        var its = WindowsOf(p).Where(w => Has(w.Title, p)).ToList();
        if (its.Exists(w => WindowsPages.IsPrivate(w.Window, w.Title)))
        {
            return "";
        }

        foreach (var (window, _, program) in its)
        {
            if (WebAddresses.Clean(WindowsPages.AddressOf(window, program)) is { Length: > 0 } address)
            {
                return address;
            }
        }

        return "";
    });

    /// <summary>The name of the site, when it is one that is known for what it plays.</summary>
    public static string SiteOf(Playing playing) => WebSites.IsName(playing.Player) && playing.Browser.Length > 0 ? playing.Player : Once(_sites, playing, Find);

    private static string Find(Playing playing)
    {
        // The titles of windows are there for the asking.
        var windows = WindowsOf(playing);
        foreach (var (window, title, program) in windows)
        {
            if (Has(title, playing) && !WindowsPages.IsPrivate(window, title) && WebSites.OfTitle(WindowsPages.WithoutBrowser(title)) is { Length: > 0 } site)
            {
                return site;
            }
        }

        return windows.Count == 0 ? "" : Choose(WindowsPages.All(Players.Name, program => IsPlayer(playing, program)), playing);
    }

    /// <summary>The site of the page with the title of what plays, or of the only one that is heard.</summary>
    internal static string Choose(IReadOnlyList<Page> pages, Playing playing)
    {
        var its = pages.Where(p => Has(p.Title, playing)).ToList();
        if (its.Count == 0)
        {
            its = [.. pages.Where(p => p.IsHeard)];
        }

        var sites = its.Select(p => p.IsPrivate ? "" : WebSites.OfAddress(p.Address) is { Length: > 0 } site ? site : WebSites.OfTitle(p.Title)).Distinct().ToList();
        return sites is [var one] ? one : "";
    }

    /// <summary>Whether something plays in this browser. The kin of Firefox go by a number that comes from their folder.</summary>
    internal static bool IsPlayer(string player, string program) =>
        Players.Name(program).Equals(player, StringComparison.OrdinalIgnoreCase) || (WindowsPages.IsFirefox(program) && WindowsApps.IsNumber(player));

    private static bool IsPlayer(Playing playing, string program) => IsPlayer(playing.Browser.Length > 0 ? playing.Browser : playing.Player, program);

    private static bool Has(string title, Playing playing) => playing.Title.Length > 0 && title.Contains(playing.Title, StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<(nint Window, string Title, string Program)> WindowsOf(Playing playing) => WindowsPages.Windows(program => IsPlayer(playing, program));

    private static string Once(ConcurrentDictionary<(string, string), string> known, Playing playing, Func<Playing, string> find)
    {
        var key = (playing.Player, playing.Track);
        if (known.TryGetValue(key, out var before))
        {
            return before;
        }

        var found = playing.Title.Length == 0 ? "" : find(playing);
        if (found.Length > 0)
        {
            if (known.Count > 100)
            {
                known.Clear();
            }

            known[key] = found;
        }

        return found;
    }
}
