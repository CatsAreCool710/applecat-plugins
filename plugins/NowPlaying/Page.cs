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

/// <summary>A page that a browser has open.</summary>
/// <param name="Address">Its whole address, or empty when the browser doesn't tell it.</param>
/// <param name="Browser">The name of the browser.</param>
/// <param name="Window">Which of the browser windows it is in, from 0, the one used last.</param>
/// <param name="IsShown">It is the one that its window shows.</param>
/// <param name="IsHeard">It makes a sound.</param>
/// <param name="IsPrivate">It is in a window that keeps no history.</param>
internal sealed record Page(string Title, string Address, string Browser, int Window, bool IsShown, bool IsHeard, bool IsPrivate)
{
    /// <summary>It stands for a browser whose tabs changed while it was asked, so nothing of them is known for sure. It is told to nobody, as a private one.</summary>
    public bool IsUnsure { get; init; }

    /// <summary>The window that it is in, as Windows knows it, or 0.</summary>
    public nint Handle { get; init; }

    /// <summary>Which tab it is, when the browser gives it an identity of its own.</summary>
    public string TabId { get; init; } = "";
}
