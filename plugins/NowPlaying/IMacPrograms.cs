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

/// <summary>A program that is running.</summary>
/// <param name="Id">Of its process, so that a question can't start one that was closed.</param>
/// <param name="Name">As macOS calls it, such as Music.</param>
internal sealed record MacProgram(int Id, string Name);

/// <summary>Whether macOS lets this program ask another.</summary>
internal enum MacConsent
{
    Given,
    Refused,

    /// <summary>The user hasn't been asked yet, or hasn't answered.</summary>
    Unknown,

    /// <summary>It was closed just now, or can't be asked.</summary>
    None,
}

/// <summary>What programs on a Mac tell each other. Tests have made up ones.</summary>
internal interface IMacPrograms
{
    /// <summary>Those of these names that are running.</summary>
    IReadOnlyList<MacProgram> Running(IReadOnlyCollection<string> names);

    /// <summary>Those of these that make a sound now, which macOS tells without a permission.</summary>
    IReadOnlyList<MacProgram> Heard(IReadOnlyList<MacProgram> of);

    /// <summary>Those of these that have a window on the screen, the one used last first.</summary>
    IReadOnlyList<MacProgram> InFront(IReadOnlyList<MacProgram> of);

    /// <summary>When it was started, or null when that isn't known.</summary>
    DateTimeOffset? StartedAt(MacProgram program);

    /// <summary>With <paramref name="asks"/>, macOS asks the user when it hasn't yet, and this waits for the answer.</summary>
    MacConsent ConsentOf(MacProgram program, bool asks);

    /// <summary>
    /// What a program answers: a text, a number, true or false, a list of those, or null when it doesn't. It never makes macOS
    /// ask the user. For how <paramref name="what"/> is written, see <see cref="MacWords.Of"/>.
    /// </summary>
    object? Ask(MacProgram program, string what);

    /// <summary>Has a program do something, such as hookNext, with one of its things or by itself. False when it didn't.</summary>
    bool Tell(MacProgram program, string deed, string with = "");

    /// <summary>Changes something of a program to a number, true or false, or a <see cref="MacCode"/>.</summary>
    bool Change(MacProgram program, string what, object to);
}

/// <summary>One of the choices that a program has, by its code of four letters.</summary>
internal readonly record struct MacCode(string Text)
{
    public override string ToString() => Text;
}
