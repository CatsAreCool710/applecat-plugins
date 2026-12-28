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

using System.Diagnostics;
using System.Globalization;

namespace SystemInfo;

/// <summary>
/// How often and for how long AppleCat was open, since the plugin was installed. A run is known by
/// when AppleCat was started, so loading the plugin again doesn't count.
/// </summary>
internal sealed class AppUsage
{
    private readonly string _file;
    private readonly DateTime _started;
    private readonly Func<DateTime> _now;
    private long _runs;
    private long _before;

    public AppUsage(string file, DateTime started, Func<DateTime> now)
    {
        (_file, _started, _now) = (file, started, now);
        try
        {
            // How many runs there were, seconds of those before the last, when the last began, and its seconds.
            var kept = File.Exists(file) ? File.ReadAllText(file).Split(' ').Select(n => long.Parse(n, CultureInfo.InvariantCulture)).ToArray() : [];
            if (kept is [var runs, var before, var began, var lasted])
            {
                var isSame = Math.Abs(began - started.Ticks) < TimeSpan.TicksPerSecond * 2;
                (_runs, _before) = isSame ? (runs, before) : (runs + 1, before + lasted);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or OverflowException)
        {
            // It starts again.
        }

        _runs = Math.Max(1, _runs);
        Keep();
    }

    public static DateTime AppStarted()
    {
        using var process = Process.GetCurrentProcess();
        return process.StartTime.ToUniversalTime();
    }

    public long Runs => _runs;

    /// <summary>How long it is open now.</summary>
    public TimeSpan Now => _now() is var now && now > _started ? now - _started : TimeSpan.Zero;

    public TimeSpan All => TimeSpan.FromSeconds(_before) + Now;

    public void Keep()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file, string.Create(CultureInfo.InvariantCulture, $"{_runs} {_before} {_started.Ticks} {(long)Now.TotalSeconds}"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // There is another time in an hour.
        }
    }
}
