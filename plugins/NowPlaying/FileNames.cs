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

/// <summary>What the name of a file tells, for a player that shows only that.</summary>
internal static class FileNames
{
    private static readonly HashSet<string> _videos = new(StringComparer.OrdinalIgnoreCase)
        { ".mkv", ".mp4", ".m4v", ".avi", ".mov", ".wmv", ".webm", ".mpg", ".mpeg", ".ts", ".m2ts", ".flv", ".ogv", ".vob", ".3gp" };

    private static readonly HashSet<string> _music = new(StringComparer.OrdinalIgnoreCase)
        { ".mp3", ".flac", ".ogg", ".oga", ".opus", ".m4a", ".m4b", ".aac", ".wav", ".wma", ".aif", ".aiff", ".ape", ".wv", ".mka", ".ac3", ".dsf", ".mid", ".mod", ".xm", ".s3m", ".it" };

    /// <summary>These are also the endings of sites and of files with code, which a page can have in its title.</summary>
    private static readonly HashSet<string> _others = new(StringComparer.OrdinalIgnoreCase) { ".ts", ".it", ".mod" };

    /// <summary>Whether a title that a player tells is only the name of a file.</summary>
    public static bool IsOne(string title) => Path.GetExtension(title) is var ending && (_videos.Contains(ending) || _music.Contains(ending)) && !_others.Contains(ending);

    /// <summary>Whether a title is the name of this very file, with or without its ending.</summary>
    public static bool IsOf(string title, string file)
    {
        var name = Path.GetFileName(file);
        return title.Length > 0 && file.Length > 0 && (title.Equals(name, StringComparison.OrdinalIgnoreCase) || title.Equals(Path.GetFileNameWithoutExtension(name), StringComparison.OrdinalIgnoreCase)
            || Read(title).Name.Equals(Read(name).Name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The name without its ending, when that is one of music or video, and which it is.</summary>
    public static (string Name, string Type) Read(string name)
    {
        var ending = Path.GetExtension(name);
        var type = _videos.Contains(ending) ? "video" : _music.Contains(ending) ? "music" : "";
        name = type.Length > 0 && name.Length > ending.Length ? name[..^ending.Length].Trim() : name.Trim();

        // Some files have no spaces in their names, but something in place of each.
        return (name.Contains(' ', StringComparison.Ordinal) ? name : name.Replace("%20", " ", StringComparison.Ordinal).Replace('_', ' '), type);
    }

    /// <summary>A track from text such as "Artist - Title" or the name of a file.</summary>
    public static Playing Track(string text, string player)
    {
        var (name, type) = Read(text);
        var dash = type == "video" ? -1 : name.IndexOf(" - ", StringComparison.Ordinal);
        return dash > 0 && name[(dash + 3)..].Trim() is { Length: > 0 } title ? new(title, player) { Artist = name[..dash].Trim(), Type = type, IsFileName = type.Length > 0 }
            : new(name, player) { Type = type, IsFileName = type.Length > 0 };
    }
}
