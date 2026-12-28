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

    private static readonly MacPages? _mac = OperatingSystem.IsMacOS() ? new(new MacPrograms()) : null;

    /// <summary>Safari doesn't tell which of its windows are private, so the user decides.</summary>
    public static ExtensionSetting? Safari { get; } = new("safari", "Include Safari (it doesn't tell which windows are private, so those could be told too)", "off") { Kind = ExtensionSettingKind.Switch };

    public static IReadOnlyList<Page> All(bool takesSafari) => _mac?.All(takesSafari) ?? [];

    /// <summary>Has macOS ask the user before the browsers can be asked, where it hasn't yet.</summary>
    public static Task AllowAsync(bool takesSafari) => _mac is { } mac ? Task.Run(() => mac.AllowAsync(takesSafari)) : Task.CompletedTask;

    /// <summary>Why nothing is known of a browser that is open, or empty.</summary>
    public static string WhyNot(bool takesSafari) => _mac is not { } mac ? "" : mac.WhyNot(takesSafari) is { Length: > 0 } why ? why
        : !takesSafari && mac.IsSafariOpen ? "Safari doesn't tell which of its windows are private, so it is left out. The settings of Browser extras can include it" : "";
}
