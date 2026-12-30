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

/// <summary>
/// Reads what was added to the files of a folder since the last time. They can be hundreds of
/// megabytes, and grow while the tool works. Only whole lines are handed on, and none that is longer
/// than any with numbers in it can be.
/// </summary>
internal sealed class NewLines(string folder, string? archive = null)
{
    private const int Longest = 64 << 20;
    private const int MostOlder = 20;

    /// <summary>How far each file was read, and when it was written to last.</summary>
    private readonly Dictionary<string, (long To, DateTimeOffset WrittenAt)> _read = new(StringComparer.OrdinalIgnoreCase);

    public delegate void Reader(string file, ReadOnlyMemory<byte> line);

    /// <summary>Reads the files that changed since a time, oldest first, and always the newest one.</summary>
    /// <param name="restarted">Called for a file that is read from its beginning again, since it got shorter or nobody wrote to it for long.</param>
    /// <param name="isEnough">Older files are read too, the newest of them first, until it is so.</param>
    /// <param name="isNeeded">Whether what a file has is needed for another one, however old it is.</param>
    public void Read(DateTimeOffset since, DateTimeOffset oldest, Reader reader, Action<string> restarted, Func<bool>? isEnough = null, Func<string, bool>? isNeeded = null)
    {
        var files = new List<FileInfo>();
        void Collect(string place)
        {
            try
            {
                foreach (var file in new DirectoryInfo(place).EnumerateFiles("*.jsonl", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                {
                    // What a folder says of a file that a program still has open can be old.
                    file.Refresh();
                    if (file.Exists)
                    {
                        files.Add(file);
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // One of the two folders may not be there.
            }
        }

        Collect(folder);
        if (archive is not null)
        {
            Collect(archive);
        }

        var older = isNeeded is null ? [] : files.FindAll(f => f.LastWriteTimeUtc < since.UtcDateTime);
        files = [.. files.Where(f => f.LastWriteTimeUtc >= oldest.UtcDateTime).OrderBy(f => f.LastWriteTimeUtc).ThenBy(f => f.FullName, StringComparer.Ordinal)];

        var isNew = files.ToLookup(f => f.LastWriteTimeUtc >= since.UtcDateTime || f == files[^1]);
        foreach (var file in isNew[true])
        {
            Read(file, reader, restarted);
        }

        foreach (var file in isNew[false].Reverse().Take(MostOlder).TakeWhile(_ => isEnough?.Invoke() == false))
        {
            Read(file, reader, restarted);
        }

        // The beginning of a fork can refer to a conversation from before this week.
        while (older.Count > 0)
        {
            var needed = older.FindAll(f => isNeeded?.Invoke(archive is null ? f.FullName : f.Name) == true);
            if (needed.Count == 0)
            {
                break;
            }

            foreach (var file in needed)
            {
                older.Remove(file);
                Read(file, reader, restarted);
            }
        }

        // They would only add up while AppleCat is open. One that is written to again after all is read anew.
        foreach (var file in _read.Where(r => r.Value.WrittenAt < oldest).Select(r => r.Key).ToList())
        {
            if (isNeeded?.Invoke(file) != true)
            {
                _read.Remove(file);
                restarted(file);
            }
        }
    }

    private void Read(FileInfo file, Reader reader, Action<string> restarted)
    {
        try
        {
            // Moving a conversation to the archive leaves its name and contents alone.
            var name = archive is null ? file.FullName : file.Name;
            var from = _read.GetValueOrDefault(name).To;
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length < from)
            {
                from = 0;
                restarted(name);
            }

            // Nothing is new in most of them.
            _read[name] = (stream.Length == from ? from : from + Read(stream, from, line => reader(name, line)), file.LastWriteTimeUtc);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // It is there the next time, or gone.
        }
    }

    /// <summary>Returns how much was read, up to the end of the last whole line.</summary>
    private static long Read(FileStream stream, long from, Action<ReadOnlyMemory<byte>> reader)
    {
        stream.Position = from;
        var buffer = new byte[1 << 20];
        var (held, done) = (0, 0L);
        var isTooLong = false;
        while (stream.Read(buffer, held, buffer.Length - held) is > 0 and var count)
        {
            // What was held has no end of a line in it.
            var (start, end) = (0, held + count);
            for (var at = held; Array.IndexOf(buffer, (byte)'\n', at, end - at) is >= 0 and var stop; at = start)
            {
                if (!isTooLong)
                {
                    try
                    {
                        reader(buffer.AsMemory(start, stop - start));
                    }
                    catch (Exception e) when (e is InvalidOperationException or FormatException or System.Text.Json.JsonException)
                    {
                        // JSON can be readable until the first time a string in it is used.
                    }
                }

                (start, isTooLong) = (stop + 1, false);
            }

            done += start;
            held = end - start;
            Buffer.BlockCopy(buffer, start, buffer, 0, held);
            if (held >= Longest)
            {
                // The rest of it is passed over as well.
                (done, held, isTooLong) = (done + held, 0, true);
            }
            else if (held == buffer.Length)
            {
                Array.Resize(ref buffer, buffer.Length * 2);
            }
        }

        return done;
    }
}
