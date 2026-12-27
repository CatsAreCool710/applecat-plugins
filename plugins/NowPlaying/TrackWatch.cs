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

/// <summary>
/// Knows when a new track is to be announced and where: once it has played for a while, so that one
/// that is skipped isn't, never twice running, and in each place only so often.
/// </summary>
internal sealed class TrackWatch
{
    private readonly Dictionary<string, (string Track, DateTimeOffset At)> _told = new(StringComparer.OrdinalIgnoreCase);
    private string? _track;
    private TimeSpan _played;
    private DateTimeOffset? _seenAt;

    /// <summary>What was playing as this began is no news.</summary>
    private string? _first;

    /// <summary>Nothing is to be announced now, and later it starts anew.</summary>
    public void Forget()
    {
        _told.Clear();
        (_track, _first, _seenAt, _played) = (null, null, null, TimeSpan.Zero);
    }

    /// <summary>Takes what plays now, or null for nothing, and gives where it is to be told.</summary>
    public IReadOnlyList<string> See(string? track, DateTimeOffset now, IReadOnlyList<string> places, TimeSpan after, TimeSpan every)
    {
        var isStart = _seenAt is null;
        var passed = now - (_seenAt ?? now);
        _seenAt = now;
        if (isStart)
        {
            _first = track;
        }

        if (track is null)
        {
            // Paused. The same track goes on where it was.
            return [];
        }

        if (track != _track)
        {
            (_track, _played) = (track, TimeSpan.Zero);
        }
        else
        {
            _played += passed;
        }

        if (track == _first)
        {
            return [];
        }

        _first = null;
        if (_played < after)
        {
            return [];
        }

        var due = places.Where(p => !_told.TryGetValue(p, out var told) || (told.Track != track && now - told.At >= every)).ToList();
        due.ForEach(p => _told[p] = (track, now));
        return due;
    }
}
