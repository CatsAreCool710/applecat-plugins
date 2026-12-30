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

namespace SystemInfo;

/// <summary>
/// Runs commands on other threads and keeps what they said for a minute. The one who asks waits a
/// moment for the first answer and never again, since that may be the thread of the window.
/// </summary>
internal sealed class Remembered(Func<string, string[], string> run, Func<Task<string>, bool>? wait = null)
{
    private static readonly TimeSpan _patience = TimeSpan.FromMilliseconds(700);
    private static readonly TimeSpan _fresh = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan _pause = TimeSpan.FromSeconds(5);
    private readonly ConcurrentDictionary<string, Answer> _answers = new(StringComparer.Ordinal);

    /// <summary>
    /// Asks for something that never changes, until it is known. Nothing can mean that a command wasn't
    /// done yet, so that is asked again, but not each time: it can also be all there is.
    /// </summary>
    internal static Func<string> Once(Func<string> read, TimeProvider? time = null)
    {
        var (known, askedAt, isAsked, one) = ("", 0L, false, new Lock());
        time ??= TimeProvider.System;
        return () =>
        {
            lock (one)
            {
                if (known.Length == 0 && (!isAsked || time.GetElapsedTime(askedAt) >= _pause))
                {
                    known = read();
                    (askedAt, isAsked) = (time.GetTimestamp(), true);
                }

                return known;
            }
        };
    }

    private sealed class Answer
    {
        public string? Text { get; set; }

        public Task<string>? Asking { get; set; }

        public long AskedAt { get; set; }
    }

    public string Ask(string command, string[] words)
    {
        var answer = _answers.GetOrAdd(string.Join('\0', [command, .. words]), static _ => new());
        lock (answer)
        {
            if (answer.Asking is { IsCompleted: true } done)
            {
                (answer.Text, answer.Asking) = (done is { IsCompletedSuccessfully: true, Result.Length: > 0 } ? done.Result : answer.Text ?? "", null);
            }

            if (answer.Asking is null && (answer.Text is null || TimeProvider.System.GetElapsedTime(answer.AskedAt) > _fresh))
            {
                (answer.Asking, answer.AskedAt) = (Task.Run(() => run(command, words)), TimeProvider.System.GetTimestamp());
            }

            if (answer.Text is null && answer.Asking is { } asking && (wait?.Invoke(asking) ?? asking.Wait(_patience)))
            {
                (answer.Text, answer.Asking) = (asking.Result, null);
            }

            return answer.Text ?? "";
        }
    }
}
