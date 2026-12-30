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

using ATL;

namespace NowPlaying;

/// <summary>Reads from the file itself what its player doesn't tell.</summary>
internal static class AudioFiles
{
    private static readonly TimeSpan _patience = TimeSpan.FromMilliseconds(250);
    // Its console is the user's own when AppleCat runs in a terminal.
    static AudioFiles() => Settings.OutputStacktracesToConsole = false;

    private static readonly Dictionary<string, Task<Playing?>> _recent = new(StringComparer.Ordinal);
    private static readonly Queue<string> _order = new();

    public static Task<Playing> CompleteAsync(Playing its) => CompleteAsync(its, Read);

    internal static async Task<Playing> CompleteAsync(Playing its, Func<string, Playing?> read)
    {
        if (its.File.Length == 0)
        {
            return its;
        }

        // Several players can have a file open. Share the work even while the drive wakes up.
        Task<Playing?> reading;
        lock (_recent)
        {
            if (!_recent.TryGetValue(its.File, out var found))
            {
                if (_recent.Count == 8)
                {
                    _recent.Remove(_order.Dequeue());
                }

                _order.Enqueue(its.File);
                _recent[its.File] = found = Task.Run(() => read(its.File));
            }

            reading = found;
        }

        try
        {
            // It can be on a drive that has to wake up first. Next time it is there.
            return await reading.WaitAsync(_patience).ConfigureAwait(false) is { } facts ? Join(its, facts) : Named(its, "");
        }
        catch (TimeoutException)
        {
            return Named(its, "");
        }
    }

    /// <summary>
    /// A player that finds no title in a file gives its name instead, and doesn't say so. When the file has
    /// a title after all, that one is told and not its name.
    /// </summary>
    private static Playing Named(Playing its, string title) => title.Length > 0
        ? its.IsFileName ? its with { Title = title, IsFileName = false } : its
        : its with { IsFileName = its.IsFileName || FileNames.IsOf(its.Title, its.File) || FileNames.IsOf(its.Track, its.File) };

    /// <summary>What the player says goes first.</summary>
    internal static Playing Join(Playing its, Playing facts)
    {
        static string Or(string first, string second) => first.Length > 0 ? first : second;
        static int Either(int first, int second) => first > 0 ? first : second;
        return Named(its, facts.Title) with
        {
            Album = Or(its.Album, facts.Album),
            AlbumArtist = Or(its.AlbumArtist, facts.AlbumArtist),
            Composer = Or(its.Composer, facts.Composer),
            Genre = Or(its.Genre, facts.Genre),
            Number = Either(its.Number, facts.Number),
            Count = Either(its.Count, facts.Count),
            Disc = Either(its.Disc, facts.Disc),
            Year = Either(its.Year, facts.Year),
            Length = its.Length > TimeSpan.Zero ? its.Length : facts.Length,
            Bitrate = Either(facts.Bitrate, its.Bitrate),
            SampleRate = Either(facts.SampleRate, its.SampleRate),
            Channels = Either(facts.Channels, its.Channels),
            Format = facts.Format,
            Beats = facts.Beats,
            Publisher = facts.Publisher,
            Comment = facts.Comment,
        };
    }

    internal static Playing? Read(string file)
    {
        try
        {
            if (!System.IO.File.Exists(file))
            {
                return null;
            }

            var track = new Track(file, new ReadWriteOptions { UseFileNameWhenNoTitle = false });
            if (track.AudioFormat is not { Readable: true } format)
            {
                return null;
            }

            static string Clean(string? text) => (text ?? "").Trim();
            return new(Clean(track.Title), "")
            {
                Album = Clean(track.Album),
                AlbumArtist = Clean(track.AlbumArtist),
                Composer = Clean(track.Composer),
                Genre = Clean(track.Genre),
                Number = track.TrackNumber ?? 0,
                Count = track.TrackTotal ?? 0,
                Disc = track.DiscNumber ?? 0,
                Year = track.Year ?? 0,
                Length = TimeSpan.FromMilliseconds(track.DurationMs),
                Bitrate = track.Bitrate,
                SampleRate = (int)track.SampleRate,
                Channels = track.ChannelsArrangement?.NbChannels ?? 0,
                Format = Clean(format.ShortName.Split('/')[0]),
                Beats = (int)Math.Round(track.BPM ?? 0),
                Publisher = Clean(track.Publisher),
                Comment = Clean(track.Comment),
            };
        }
#pragma warning disable CA1031 // A file that is broken in any way at all is one that tells nothing.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }
}
