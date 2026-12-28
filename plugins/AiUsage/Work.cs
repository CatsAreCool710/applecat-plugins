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

namespace AiUsage;

/// <summary>What an AI app does in a conversation.</summary>
public enum Doing
{
    /// <summary>It isn't known, or the user stopped it.</summary>
    Nothing,
    Working,

    /// <summary>It asked the user something, and goes on when they answer.</summary>
    Asking,
    Done,

    /// <summary>It ended with a mistake, such as when it couldn't be reached.</summary>
    Failed,
}

/// <summary>What an AI app does in one conversation, without what it is about.</summary>
/// <param name="At">When that began, or for one at work, when it last did something.</param>
/// <param name="Began">When the user asked for what it does, or did last.</param>
public sealed record Work(Doing Doing, DateTimeOffset At, DateTimeOffset Began)
{
    public TimeSpan Took => At - Began;
}

/// <summary>Follows the conversations with one AI app, each by the file that it is in.</summary>
internal sealed class Works
{
    /// <summary>One that did nothing for so long was closed in the middle, or waits for something that nobody knows of.</summary>
    internal static readonly TimeSpan Longest = TimeSpan.FromHours(1);
    private readonly Dictionary<string, One> _all = new(StringComparer.OrdinalIgnoreCase);

    private sealed class One
    {
        public Work? Now { get; set; }

        /// <summary>When the user asked for something that isn't done yet.</summary>
        public DateTimeOffset? Began { get; set; }

        /// <summary>The question that waits for an answer.</summary>
        public string Question { get; set; } = "";
    }

    public IReadOnlyList<Work> All => [.. _all.Values.Select(o => o.Now).OfType<Work>()];

    private One Of(string file) => _all.TryGetValue(file, out var one) ? one : _all[file] = new One();

    public void Forget(string file) => _all.Remove(file);

    /// <summary>The user wrote something. What they write while it works belongs to the same work.</summary>
    /// <param name="isSure">It works now. Some commands of the app itself look the same, and are done at once.</param>
    public void Ask(string file, DateTimeOffset at, bool isSure = true)
    {
        var one = Of(file);
        if (one.Now is not { Doing: Doing.Working or Doing.Asking } now || at - now.At > Longest)
        {
            one.Began = at;
        }

        if (isSure)
        {
            one.Question = "";
            one.Now = new(Doing.Working, at, one.Began ??= at);
        }
    }

    /// <summary>It does something. A question can still be open beside that.</summary>
    public void GoOn(string file, DateTimeOffset at)
    {
        var one = Of(file);
        if (one.Question.Length == 0)
        {
            one.Now = new(Doing.Working, at, one.Began ??= at);
        }
    }

    public void Question(string file, DateTimeOffset at, string id)
    {
        var one = Of(file);
        one.Question = id;
        one.Now = new(Doing.Asking, at, one.Began ??= at);
    }

    /// <summary>Something that it waited for is there, such as the answer to its question.</summary>
    public void Answer(string file, DateTimeOffset at, string id)
    {
        var one = Of(file);
        if (one.Question == id)
        {
            one.Question = "";
        }

        GoOn(file, at);
    }

    /// <summary>It ended. The end can be written down in several parts, and only the first counts.</summary>
    public void End(string file, DateTimeOffset at, Doing how)
    {
        var one = Of(file);
        if (one.Began is { } began)
        {
            one.Now = new(how, at, began);
            (one.Began, one.Question) = (null, "");
        }
    }
}
