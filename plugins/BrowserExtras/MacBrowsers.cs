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

/// <summary>The browsers of a Mac.</summary>
internal static class Browsers
{
    public const string About = "The tabs of your browsers. Private windows are counted, but not looked into.";

    /// <summary>The address of a tab in the background is known too, so there is nothing to choose about those without.</summary>
    public static bool TellEveryAddress => true;

    private static readonly MacPages? _mac = OperatingSystem.IsMacOS() ? new(new MacPrograms()) : null;

    /// <summary>Safari doesn't tell which of its windows are private, so the user decides.</summary>
    public static ExtensionSetting? Safari { get; } = new("safari", "Include Safari (it doesn't tell which windows are private, so those could be told too)", "off") { Kind = ExtensionSettingKind.Switch };

    /// <summary>What is open, and why the page that was used last isn't among that, or empty.</summary>
    public static (IReadOnlyList<Page> Pages, string WhyNotLast) All(bool takesSafari, IReadOnlyCollection<string> ignored) => _mac?.All(takesSafari, ignored) ?? ([], "");

    /// <summary>Has macOS ask the user before the browsers can be asked, where it hasn't yet.</summary>
    public static Task AllowAsync(bool takesSafari, IReadOnlyCollection<string> ignored) => _mac is { } mac ? Task.Run(() => mac.AllowAsync(takesSafari, ignored)) : Task.CompletedTask;

    /// <summary>Why nothing is known of a browser that is open, or empty. With a name, only of browsers of that name.</summary>
    public static string WhyNot(bool takesSafari, IReadOnlyCollection<string> ignored, string name) => _mac?.WhyNot(takesSafari, ignored, name) ?? "";
}
