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

namespace ChannelGuard;

/// <summary>What nobody may do in a channel. A number of 0 allows it.</summary>
internal sealed record Limits(
    int FloodLines, TimeSpan FloodTime, int RepeatTimes, TimeSpan RepeatTime, int CapsPercent, int CapsLength, IReadOnlyList<string> Words);

/// <summary>Remembers what each person said lately in one channel, and tells when it breaks a rule.</summary>
internal sealed class Watch(TimeProvider clock)
{
    /// <summary>What was on its way already when someone was told off doesn't count again.</summary>
    internal static readonly TimeSpan Grace = TimeSpan.FromSeconds(4);

    private const int Most = 1000;

    private readonly Dictionary<string, Record> _people = new(StringComparer.OrdinalIgnoreCase);

    private sealed class Record
    {
        public List<(DateTimeOffset At, string Text)> Lines { get; } = [];

        public DateTimeOffset Last { get; set; }

        public DateTimeOffset? Offended { get; set; }

        public int Offences { get; set; }
    }

    /// <summary>Takes in what someone said. Returns what is wrong with it, or null.</summary>
    public string? See(string who, string text, Limits limits)
    {
        var now = clock.GetUtcNow();
        var record = Of(who, now);
        var longest = limits.FloodTime > limits.RepeatTime ? limits.FloodTime : limits.RepeatTime;
        record.Lines.RemoveAll(l => now - l.At > longest);
        if (now - record.Offended < Grace)
        {
            return null;
        }

        record.Lines.Add((now, text.Trim()));

        var reason = limits.FloodLines > 0 && record.Lines.Count(l => now - l.At <= limits.FloodTime) >= limits.FloodLines ? "Too many messages at once"
            : limits.RepeatTimes > 0 && record.Lines.Count(l => now - l.At <= limits.RepeatTime && l.Text.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase)) >= limits.RepeatTimes
                ? "Saying the same again and again"
            : IsShouting(text, limits) ? "Writing in capitals"
            : limits.Words.Any(w => IsIn(w, text)) ? "Words that aren't wanted here"
            : null;
        if (reason is not null)
        {
            record.Lines.Clear();
        }

        return reason;
    }

    /// <summary>Counts an offence. Returns which one it is: 1 for the first, or when the last is long ago.</summary>
    public int Offend(string who, TimeSpan forget)
    {
        var now = clock.GetUtcNow();
        var record = Of(who, now);
        record.Offences = now - record.Offended <= forget ? record.Offences + 1 : 1;
        record.Offended = now;
        return record.Offences;
    }

    private Record Of(string who, DateTimeOffset now)
    {
        if (!_people.TryGetValue(who, out var record))
        {
            if (_people.Count >= Most)
            {
                foreach (var old in _people.OrderBy(p => p.Value.Last).Take(Most / 4).Select(p => p.Key).ToList())
                {
                    _people.Remove(old);
                }
            }

            _people[who] = record = new Record();
        }

        record.Last = now;
        return record;
    }

    private static bool IsShouting(string text, Limits limits)
    {
        // Alphabets without capitals have neither.
        var letters = text.Count(c => char.IsUpper(c) || char.IsLower(c));
        return limits.CapsPercent > 0 && letters >= Math.Max(1, limits.CapsLength) && text.Count(char.IsUpper) * 100 >= letters * limits.CapsPercent;
    }

    /// <summary>A word by itself, or with * for any letters.</summary>
    private static bool IsIn(string word, string text)
    {
        var from = 0;
        var isOpenBefore = word.StartsWith('*');
        var isOpenAfter = word.EndsWith('*');
        word = word.Trim('*', ' ');
        while (word.Length > 0 && from < text.Length && text.IndexOf(word, from, StringComparison.OrdinalIgnoreCase) is >= 0 and var at)
        {
            var end = at + word.Length;
            if ((isOpenBefore || at == 0 || !char.IsLetterOrDigit(text[at - 1])) && (isOpenAfter || end == text.Length || !char.IsLetterOrDigit(text[end])))
            {
                return true;
            }

            from = at + 1;
        }

        return false;
    }
}
