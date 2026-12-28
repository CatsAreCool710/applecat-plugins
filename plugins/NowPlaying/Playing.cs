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

/// <summary>What one player has open.</summary>
internal sealed record Playing(string Title, string Player)
{
    /// <summary>The browser that it plays in, when the player's name is another, such as that of a site installed as an app.</summary>
    public string Browser { get; init; } = "";

    /// <summary>Its title is only the name of a file on this computer, which can say something that was never meant for others.</summary>
    public bool IsFileName { get; init; }

    public string Artist { get; init; } = "";

    public string Album { get; init; } = "";

    public string AlbumArtist { get; init; } = "";

    public string Genre { get; init; } = "";

    public string Subtitle { get; init; } = "";

    public string Composer { get; init; } = "";

    /// <summary>On the web. Where a file is on the computer is nobody else's business.</summary>
    public string Address { get; init; } = "";

    /// <summary>The site that it is on, when the player tells the address and it is a known one.</summary>
    public string Site { get; init; } = "";

    public string Type { get; init; } = "";

    public int Number { get; init; }

    public int Count { get; init; }

    public int Disc { get; init; }

    public int Year { get; init; }

    /// <summary>Where it is on this computer, to read more from it. This is never told to anyone.</summary>
    public string File { get; init; } = "";

    /// <summary>In kilobits a second.</summary>
    public int Bitrate { get; init; }

    /// <summary>In hertz.</summary>
    public int SampleRate { get; init; }

    public int Channels { get; init; }

    /// <summary>The kind of file, such as MP3.</summary>
    public string Format { get; init; } = "";

    public int Beats { get; init; }

    public string Publisher { get; init; } = "";

    public string Comment { get; init; } = "";

    /// <summary>Its place in the player's list, and how long that is.</summary>
    public int Place { get; init; }

    public int ListLength { get; init; }

    /// <summary>How loud it is, in percent, or null when that isn't known.</summary>
    public int? Volume { get; init; }

    public double Speed { get; init; } = 1;

    public TimeSpan Length { get; init; }

    public TimeSpan Position { get; init; }

    public bool IsPlaying { get; init; } = true;

    public bool IsShuffled { get; init; }

    public string Repeat { get; init; } = "";

    /// <summary>Many videos have the artist in their title already.</summary>
    public string Track => Artist.Length > 0 && !Title.StartsWith(Artist + " - ", StringComparison.OrdinalIgnoreCase) ? $"{Artist} - {Title}" : Title;
}
