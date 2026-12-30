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
using AppleCat.Core;

namespace NowPlaying;

/// <summary>
/// The page that plays something. Windows isn't told it, so it is looked for among the tabs of the
/// browser, by its title or because the browser says that it makes a sound.
/// </summary>
internal static class WindowsBrowsers
{
    /// <summary>What a page told while it was shown, for when another tab is shown and it plays on.</summary>
    internal sealed record Seen(nint Window, string Address, DateTimeOffset At, string TabId);

    /// <summary>How long that is likely to be the same page, besides the length of what plays.</summary>
    private static readonly TimeSpan _likely = TimeSpan.FromMinutes(10);
    private static readonly ConcurrentDictionary<(string Player, string Track), Seen> _seen = new();
    private static readonly ConcurrentDictionary<(string Player, string Track), (string Site, long At)> _sites = new();

    /// <summary>The address, or nothing when it can't be known. Only the tab that a window shows tells it.</summary>
    public static string AddressOf(Playing playing)
    {
        if (playing.Title.Length == 0)
        {
            return "";
        }

        var windows = WindowsOf(playing);
        var shown = windows.Where(w => Has(w.Title, playing)).Select(w => WindowsPages.IsPrivate(w.Window, w.Title) ? (w.Window, (string?)null) : (w.Window, WindowsPages.AddressOf(w.Window, w.Program))).ToList();
        var key = (playing.Player, playing.Track);
        var its = Decide(shown, _seen.GetValueOrDefault(key), playing, [.. windows.Select(w => w.Window)], () => WindowsPages.All(Players.Name, program => IsPlayer(playing, program), withIdentity: true), DateTimeOffset.UtcNow);
        if (its is null)
        {
            _seen.TryRemove(key, out _);
            return "";
        }

        if (_seen.Count > 100)
        {
            _seen.Clear();
        }

        _seen[key] = its;
        return its.Address;
    }

    /// <summary>
    /// The page that plays, or null when it can't be told for sure: of several with the same title it can
    /// be any. Only the same tab in the same window can keep its address in the background.
    /// </summary>
    /// <param name="shown">The windows that show a page with its title, and the address of that page, or null for a private one.</param>
    /// <param name="open">Every window of the browser.</param>
    internal static Seen? Decide(IReadOnlyList<(nint Window, string? Address)> shown, Seen? before, Playing playing, IReadOnlyList<nint> open, Func<IReadOnlyList<Page>> tabs, DateTimeOffset now)
    {
        // When one that keeps no history has the same title, it can be that one that plays.
        if (shown.Any(w => w.Address is null))
        {
            return null;
        }

        if (shown.Count > 0)
        {
            var addresses = shown.Select(w => WebAddresses.Clean(w.Address!)).Distinct().ToList();
            if (addresses is not [{ Length: > 0 } one])
            {
                return null;
            }

            var window = shown[0].Window;
            var id = shown.Count == 1 && tabs().Where(t => Has(t.Title, playing)).ToList() is [{ IsShown: true, IsPrivate: false } tab]
                && tab.Handle == window && WebAddresses.Clean(tab.Address) == one ? tab.TabId : "";
            return new(window, one, now, id);
        }

        if (before is not { TabId.Length: > 0 } || !open.Contains(before.Window) || now - before.At >= playing.Length + _likely)
        {
            return null;
        }

        return tabs().Where(t => Has(t.Title, playing)).ToList() is [{ IsShown: false, IsPrivate: false, IsUnsure: false, Address.Length: 0 } its]
            && its.Handle == before.Window && its.TabId == before.TabId ? before : null;
    }

    /// <summary>The name of the site, when it is one that is known for what it plays.</summary>
    public static string SiteOf(Playing playing) => WebSites.IsName(playing.Player) && playing.Browser.Length > 0 ? playing.Player : Once(playing);

    private static string Find(Playing playing)
    {
        // The titles of windows are there for the asking.
        var windows = WindowsOf(playing);
        foreach (var (_, title, _) in windows)
        {
            if (Has(title, playing) && WebSites.OfTitle(WindowsPages.WithoutBrowser(title)) is { Length: > 0 } site)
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

    private static bool Has(string title, Playing playing) => playing.Title.Length > 0 && Phrases.Plain(title).Contains(Phrases.Plain(playing.Title), StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<(nint Window, string Title, string Program)> WindowsOf(Playing playing) => WindowsPages.Windows(program => IsPlayer(playing, program));

    /// <summary>It is looked for again after a minute, since the same can play somewhere else then. Looking through all tabs takes a while.</summary>
    private static string Once(Playing playing)
    {
        if (WindowsOf(playing).Any(w => Has(w.Title, playing) && WindowsPages.IsPrivate(w.Window, w.Title)))
        {
            return "";
        }

        var key = (playing.Player, playing.Track);
        if (_sites.TryGetValue(key, out var before) && TimeProvider.System.GetElapsedTime(before.At) < TimeSpan.FromMinutes(1))
        {
            return before.Site;
        }

        var found = playing.Title.Length == 0 ? "" : Find(playing);
        if (_sites.Count > 100)
        {
            _sites.Clear();
        }

        if (found.Length > 0)
        {
            _sites[key] = (found, TimeProvider.System.GetTimestamp());
        }

        return found;
    }
}
