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

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using AppleCat.Irc;

namespace SystemInfo;

/// <summary>
/// How often and for how long AppleCat was open, since the plugin was installed. A run is known by the
/// number of its process and when that was started, so loading the plugin again doesn't count, and
/// several that are open at once each do. They share one file, which only one of them changes at a time.
/// </summary>
internal sealed class AppUsage
{
    private readonly string _file;
    private readonly Run _own;
    private readonly Func<DateTime> _now;
    private readonly Func<int, DateTime, bool> _isOpen;
    private long _runs = 1;
    private long _others;
    private readonly Lock _counting = new();
    private IrcTraffic _othersMoved;
    private IrcTraffic _ownMoved;
    private readonly Func<IrcTraffic> _traffic;

    /// <param name="Process">0 when it is from before this was kept.</param>
    /// <param name="Seconds">How long it has been open.</param>
    /// <param name="Moved">What it received and sent on IRC.</param>
    private sealed record Run(int Process, long Began, long Seconds, IrcTraffic Moved)
    {
        /// <summary>The time can be told a little differently each time that it is asked for.</summary>
        public bool Is(Run other) => (Process == other.Process || Process == 0) && Math.Abs(Began - other.Began) < TimeSpan.TicksPerSecond * 2;
    }

    /// <param name="Runs">How many there were, with those that may still be open.</param>
    /// <param name="Seconds">How long those were open that are over.</param>
    /// <param name="Moved">What those moved.</param>
    private sealed record Known(long Runs, long Seconds, List<Run> Open, IrcTraffic Moved);

    /// <param name="isOpen">Whether a process that was started then still runs.</param>
    public AppUsage(string file, int process, DateTime started, Func<DateTime> now, Func<int, DateTime, bool>? isOpen = null, Func<IrcTraffic>? traffic = null)
    {
        (_file, _own, _now, _isOpen, _traffic) = (file, new(process, started.Ticks, 0, default), now, isOpen ?? IsOpen, traffic ?? (static () => default));
        Keep();
    }

    public static DateTime AppStarted()
    {
        using var process = Process.GetCurrentProcess();
        return process.StartTime.ToUniversalTime();
    }

    public long Runs => _runs;

    /// <summary>How long it is open now.</summary>
    public TimeSpan Now => _now() - new DateTime(_own.Began, DateTimeKind.Utc) is var time && time > TimeSpan.Zero ? time : TimeSpan.Zero;

    public TimeSpan All => TimeSpan.FromSeconds(_others) + Now;

    /// <summary>What every run received and sent on IRC, with this one.</summary>
    public IrcTraffic AllTraffic
    {
        get
        {
            lock (_counting)
            {
                _ownMoved = Most(_ownMoved, _traffic());
                return Sum([_othersMoved, _ownMoved]);
            }
        }
    }

    internal static IrcTraffic Sum(IEnumerable<IrcTraffic> all) =>
        all.Aggregate(default(IrcTraffic), (a, b) => new(a.LinesReceived + b.LinesReceived, a.BytesReceived + b.BytesReceived, a.LinesSent + b.LinesSent, a.BytesSent + b.BytesSent));

    /// <summary>The larger of two of the same run, since a network that is removed takes its own with it.</summary>
    private static IrcTraffic Most(IrcTraffic a, IrcTraffic b) =>
        new(Math.Max(a.LinesReceived, b.LinesReceived), Math.Max(a.BytesReceived, b.BytesReceived), Math.Max(a.LinesSent, b.LinesSent), Math.Max(a.BytesSent, b.BytesSent));

    /// <summary>Writes down how long this one is open, beside what the others wrote.</summary>
    public void Keep()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            using var turn = Turn();
            if (turn is null)
            {
                return;
            }

            var known = Read();
            var mine = known.Open.Find(r => r.Is(_own));
            var others = known.Open.FindAll(r => !r.Is(_own));

            // Those that are over are only a sum from now on.
            var over = others.FindAll(r => r.Process == 0 || !_isOpen(r.Process, new(r.Began, DateTimeKind.Utc)));
            var open = others.Except(over).ToList();
            var seconds = known.Seconds + over.Sum(r => r.Seconds);
            var moved = Sum([known.Moved, .. over.Select(r => r.Moved)]);
            (_runs, _others) = (Math.Max(1, mine is not null ? known.Runs : known.Runs + 1), seconds + open.Sum(r => r.Seconds));
            lock (_counting)
            {
                _othersMoved = Sum([moved, .. open.Select(r => r.Moved)]);
                _ownMoved = Most(_ownMoved, Most(mine?.Moved ?? default, _traffic()));
                open.Add(_own with { Seconds = Math.Max(mine?.Seconds ?? 0, (long)Now.TotalSeconds), Moved = _ownMoved });
            }
            string Line(params long[] numbers) => string.Join(' ', numbers.Select(n => n.ToString(CultureInfo.InvariantCulture)));

            // In one go, so that nobody ever finds half of it.
            var fresh = _file + ".new";
            File.WriteAllLines(fresh, [Line([_runs, seconds, .. Numbers(moved)]), .. open.Select(r => Line([r.Process, r.Began, r.Seconds, .. Numbers(r.Moved)]))]);
            File.Move(fresh, _file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // There is another time in an hour.
        }
    }

    private static long[] Numbers(IrcTraffic moved) => [moved.LinesReceived, moved.BytesReceived, moved.LinesSent, moved.BytesSent];

    /// <summary>From four numbers, or none in a file from before this was counted.</summary>
    private static IrcTraffic Moved(long[] numbers) => numbers is [var linesIn, var bytesIn, var linesOut, var bytesOut] ? new(linesIn, bytesIn, linesOut, bytesOut) : default;

    /// <summary>What is in the file. Before several could be open, that was one line: how many runs, seconds of those before the last, when the last began, and its seconds.</summary>
    private Known Read()
    {
        try
        {
            var lines = File.Exists(_file) ? File.ReadAllLines(_file).Select(l => l.Split(' ').Select(n => long.Parse(n, CultureInfo.InvariantCulture)).ToArray()).ToList() : [];
            return lines switch
            {
                [[var runs, var before, var began, var lasted]] when IsTime(began) => new(runs, before, [new(0, began, lasted, default)], default),
                [[var runs, var seconds, .. { Length: 0 or 4 } moved], .. var open] when open.TrueForAll(o => o.Length is 3 or 7 && o[0] is > 0 and <= int.MaxValue && IsTime(o[1])) =>
                    new(runs, seconds, open.ConvertAll(o => new Run((int)o[0], o[1], o[2], Moved(o[3..]))), Moved(moved)),
                _ => new(0, 0, [], default),
            };
        }
        catch (Exception e) when (e is FormatException or OverflowException)
        {
            // It starts again.
            return new(0, 0, [], default);
        }
    }

    private static bool IsTime(long ticks) => ticks >= 0 && ticks <= DateTime.MaxValue.Ticks;

    /// <summary>Waits a moment until no other AppleCat has the file. Null when that takes too long.</summary>
    private FileStream? Turn()
    {
        for (var i = 0; i < 20; i++)
        {
            try
            {
                return new FileStream(_file + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(10);
            }
        }

        return null;
    }

    private static bool IsOpen(int id, DateTime started)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return Math.Abs((process.StartTime.ToUniversalTime() - started).TotalSeconds) < 2;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // It is over, or something of the system has its number now.
            return false;
        }
    }
}
