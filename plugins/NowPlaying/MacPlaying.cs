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

/// <summary>The players and browsers of a Mac, for as long as the plugin runs.</summary>
internal sealed class MacPlaying : IDisposable
{
    /// <summary>Less than what a text waits for, so that a slow one costs only its own answers.</summary>
    private static readonly TimeSpan _patience = TimeSpan.FromMilliseconds(350);

    private readonly MacNews _news = new();
    private readonly MacPlayers _players;
    private readonly MacPages _pages;

    public MacPlaying()
    {
        var programs = new MacPrograms();
        (_players, _pages) = (new(programs, p => _news.Last(p.Name, programs.StartedAt(p))), new(programs));
    }

    public async Task<IReadOnlyList<Playing>> AskAsync()
    {
        var all = (await _players.FindAsync(takesStopped: false, _patience).ConfigureAwait(false)).Select(p => p.Its).ToList();
        return all.Exists(p => p.IsPlaying) ? all : [.. all, .. _pages.Playing()];
    }

    /// <summary>The players first. A browser is only asked about when none of them plays, and it is heard.</summary>
    public async Task AllowAsync()
    {
        await _players.AllowAsync().ConfigureAwait(false);
        if (!(await _players.FindAsync(takesStopped: false, _patience).ConfigureAwait(false)).Any(p => p.Its.IsPlaying))
        {
            await _pages.AllowHeardAsync().ConfigureAwait(false);
        }
    }

    public string WhyNot() => _players.WhyNot() is { Length: > 0 } why ? why : _pages.WhyNotHeard();

    public void Dispose() => _news.Dispose();
}
