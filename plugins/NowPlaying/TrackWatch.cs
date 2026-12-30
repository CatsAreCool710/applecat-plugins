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
    public static readonly TimeSpan Step = TimeSpan.FromSeconds(5);

    private readonly Dictionary<string, (string Track, TimeSpan At)> _told = new(StringComparer.OrdinalIgnoreCase);
    private string? _track;
    private TimeSpan _played;
    private TimeSpan _elapsed;
    private DateTimeOffset? _seenAt;

    /// <summary>What was playing as this began is no news.</summary>
    private string? _first;

    /// <summary>Whether it was on in each place when last seen, and where the user has turned it on since.</summary>
    private readonly Dictionary<string, bool> _seen = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _wanted = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Takes every place and whether it is on there, and gives those where it is. Where the user just
    /// turned it on, what plays already is told too. One that was on when it opened waits for a new track.
    /// </summary>
    public IReadOnlyList<string> Look(IEnumerable<(string Place, bool IsOn)> all)
    {
        var on = new List<string>();
        foreach (var (place, isOn) in all)
        {
            if (isOn)
            {
                on.Add(place);
                if (_seen.TryGetValue(place, out var wasOn) && !wasOn)
                {
                    _wanted.Add(place);
                    _told.Remove(place);
                }
            }
            else
            {
                _wanted.Remove(place);
            }

            _seen[place] = isOn;
        }

        return on;
    }

    /// <summary>Nothing is to be announced now, and later it starts anew.</summary>
    public void Forget()
    {
        _told.Clear();
        _elapsed = TimeSpan.Zero;
        (_track, _first, _seenAt, _played) = (null, null, null, TimeSpan.Zero);
    }

    /// <summary>Takes what plays now, or null for nothing, and gives where it is to be told.</summary>
    public IReadOnlyList<string> See(string? track, DateTimeOffset now, IReadOnlyList<string> places, TimeSpan after, TimeSpan every)
    {
        var isStart = _seenAt is null;
        // Moving the clock back must not put the last announcement in the future.
        var passed = now > _seenAt ? now - _seenAt.Value : TimeSpan.Zero;
        _elapsed += passed;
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
            // After sleep only the last two checks can count as time played.
            _played += passed > Step + Step ? Step + Step : passed;
        }

        var isFirst = track == _first;
        if (!isFirst)
        {
            _first = null;
        }

        if (_played < after)
        {
            return [];
        }

        var due = places.Where(p => (!isFirst || _wanted.Contains(p)) && (!_told.TryGetValue(p, out var told) || (told.Track != track && _elapsed - told.At >= every))).ToList();
        due.ForEach(p => _told[p] = (track, _elapsed));
        _wanted.ExceptWith(due);
        return due;
    }
}
