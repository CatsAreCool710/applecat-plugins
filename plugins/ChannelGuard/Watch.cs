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

/// <summary>Someone who says something.</summary>
/// <param name="Address">Their user name and host, when that is known.</param>
/// <param name="IsAlone">Nobody else in the channel has their host.</param>
internal sealed record Who(string Nick, string? Address = null, string? Account = null, bool IsAlone = false);

/// <summary>Remembers what each person said lately in one channel, and tells when it breaks a rule.</summary>
internal sealed class Watch(TimeProvider clock)
{
    /// <summary>What was on its way already when someone was told off doesn't count again.</summary>
    internal static readonly TimeSpan Grace = TimeSpan.FromSeconds(4);

    private const int Most = 1000;

    /// <summary>So much of one person is enough for the highest number that a setting can have.</summary>
    private const int MostLines = 100;

    private readonly List<Record> _people = [];
    private DateTimeOffset _sweptAt;

    private sealed class Record
    {
        public string Nick { get; set; } = "";

        public string? Address { get; set; }

        public string? Account { get; set; }

        public List<(DateTimeOffset At, string Text)> Lines { get; } = [];

        public DateTimeOffset Last { get; set; }

        public DateTimeOffset? Offended { get; set; }

        public int Offences { get; set; }

        /// <summary>They aren't in the channel now.</summary>
        public bool HasLeft { get; set; }

        /// <summary>Someone else was there with their address at the same time, so the address alone doesn't tell who it is any more.</summary>
        public bool IsShared { get; set; }
    }

    /// <summary>Takes in what someone said. Returns what is wrong with it, or null.</summary>
    public string? See(Who who, string text, Limits limits)
    {
        var now = clock.GetUtcNow();
        var record = Of(who, now);

        // Only what a rule needs is kept, and only for as long.
        var (flood, repeat) = (limits.FloodLines > 0 ? limits.FloodTime : TimeSpan.Zero, limits.RepeatTimes > 0 ? limits.RepeatTime : TimeSpan.Zero);
        var longest = flood > repeat ? flood : repeat;
        bool IsOld(DateTimeOffset at) => longest == TimeSpan.Zero || now - at > longest;
        if (now - _sweptAt > TimeSpan.FromMinutes(1))
        {
            _sweptAt = now;
            _people.ForEach(p => p.Lines.RemoveAll(l => IsOld(l.At)));
            _people.RemoveAll(p => p != record && p.Lines.Count == 0 && p.Offended is null);
        }

        record.Lines.RemoveAll(l => IsOld(l.At));
        if (now - record.Offended < Grace)
        {
            return null;
        }

        if (longest > TimeSpan.Zero)
        {
            record.Lines.Add((now, limits.RepeatTimes > 0 ? text.Trim() : ""));
            record.Lines.RemoveRange(0, Math.Max(0, record.Lines.Count - MostLines));
        }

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
    public int Offend(Who who, TimeSpan forget)
    {
        var now = clock.GetUtcNow();
        var record = Of(who, now);
        record.Offences = now - record.Offended <= forget ? record.Offences + 1 : 1;
        record.Offended = now;
        return record.Offences;
    }

    /// <summary>The same person has another nick now.</summary>
    public void Rename(string nick, string now)
    {
        foreach (var record in _people.Where(p => p.Nick.Equals(nick, StringComparison.OrdinalIgnoreCase)))
        {
            record.Nick = now;
        }
    }

    /// <summary>Someone left the channel, or its server lost them.</summary>
    public void Left(Who who)
    {
        foreach (var record in _people)
        {
            if (record.Nick.Equals(who.Nick, StringComparison.OrdinalIgnoreCase))
            {
                (record.HasLeft, record.IsShared) = (true, record.IsShared || !who.IsAlone);
            }
            else if (HasAddress(record, who))
            {
                // Whoever is still remembered with this address was there with them.
                record.IsShared = true;
            }
        }
    }

    /// <summary>
    /// Someone came into the channel. Who comes from the address of someone who left is taken for
    /// them, so that nobody starts over with a new nick, unless others were ever there with it too.
    /// </summary>
    public void Came(Who who)
    {
        var same = _people.Where(p => HasAddress(p, who)).ToList();
        if (!who.IsAlone)
        {
            same.ForEach(p => p.IsShared = true);
        }

        if (same.Exists(p => p.Nick.Equals(who.Nick, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        if (same.Where(p => p is { HasLeft: true, IsShared: false } && (string.IsNullOrEmpty(who.Account) || p.Account is null || p.Account.Equals(who.Account, StringComparison.OrdinalIgnoreCase)))
            .MaxBy(p => p.Last) is { } before)
        {
            (before.Nick, before.HasLeft) = (who.Nick, false);
        }
    }

    private static bool HasAddress(Record it, Who who) => who.Address is not null && who.Address.Equals(it.Address, StringComparison.OrdinalIgnoreCase);

    /// <summary>How many people and lines it remembers.</summary>
    internal (int People, int Lines) Size => (_people.Count, _people.Sum(p => p.Lines.Count));

    private Record Of(Who who, DateTimeOffset now)
    {
        if (_people.Find(p => Is(p, who)) is not { } record)
        {
            if (_people.Count >= Most)
            {
                var old = _people.OrderBy(p => p.Last).Take(Most / 4).ToHashSet();
                _people.RemoveAll(old.Contains);
            }

            _people.Add(record = new Record());
        }

        (record.Nick, record.Address, record.Last) = (who.Nick, who.Address ?? record.Address, now);
        record.Account = string.IsNullOrEmpty(who.Account) ? record.Account : who.Account;
        (record.HasLeft, record.IsShared) = (false, record.IsShared || (who.Address is not null && !who.IsAlone));
        return record;
    }

    /// <summary>
    /// Someone is known by their account, wherever they are. Without one it is their address and nick, since
    /// others can share the address. Someone with another account is never the same person.
    /// </summary>
    private static bool Is(Record it, Who who) =>
        !string.IsNullOrEmpty(who.Account) && it.Account is not null ? it.Account.Equals(who.Account, StringComparison.OrdinalIgnoreCase)
        : who.Address is null || it.Address is null ? it.Nick.Equals(who.Nick, StringComparison.OrdinalIgnoreCase)
        : it.Address.Equals(who.Address, StringComparison.OrdinalIgnoreCase) && it.Nick.Equals(who.Nick, StringComparison.OrdinalIgnoreCase);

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
