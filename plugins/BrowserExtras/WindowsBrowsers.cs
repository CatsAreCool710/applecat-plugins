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

using AppleCat.Core.Extensions;
using NowPlaying;

namespace BrowserExtras;

/// <summary>The browsers of Windows, which it lets anyone ask.</summary>
internal static class Browsers
{
    public const string About = "The tabs of your browsers. Browsers only tell the address of the tab that each window shows.";

    /// <summary>Only that of the tab that each window shows.</summary>
    public static bool TellEveryAddress => false;

    public static ExtensionSetting? Safari => null;

    /// <summary>Every browser tells here, so the page that was used last is always among them.</summary>
    public static (IReadOnlyList<Page> Pages, string WhyNotLast) All(bool _, IReadOnlyCollection<string> ignored) =>
        (Read(ignored, static wanted => WindowsPages.All(WindowsNames.Of, wanted)), "");

    internal static IReadOnlyList<Page> Read(IReadOnlyCollection<string> ignored, Func<Func<string, bool>, IReadOnlyList<Page>> windows) =>
        windows(program => !ignored.Contains(WindowsNames.Of(program), StringComparer.OrdinalIgnoreCase));

    public static Task AllowAsync(bool _, IReadOnlyCollection<string> ignored) => Task.CompletedTask;

    public static string WhyNot(bool _, IReadOnlyCollection<string> ignored, string name) => "";
}
