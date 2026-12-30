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

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using AppleCat.Irc.Text;

namespace FileServers;

/// <summary>A file that a bot gives to whoever asks.</summary>
/// <param name="Number">The number of the pack, or 0 for a file that is asked for by its name.</param>
/// <param name="Request">What to send for it.</param>
/// <param name="IsToChannel">The request goes to the channel, where the bot reads it, and not to the bot.</param>
internal sealed record FileOffer(string Bot, int Number, string Name, string Size, string Request, bool IsToChannel)
{
    /// <summary>The user asked for a number, so only the bot knows what it is called.</summary>
    public bool IsUnnamed { get; init; }

    /// <summary>Where the bot offered it, or its list was asked for.</summary>
    public string? Channel { get; init; }

    public DateTimeOffset OfferedAt { get; init; }

    public string Key => Number > 0 ? $"{Bot}#{Number}" : $"{Bot}!{Name}";

    public string Text => $"{Name}{(Size.Length > 0 ? ", " + Size : "")}, {Bot}{(Number > 0 ? " #" + Number.ToString(CultureInfo.InvariantCulture) : "")}";
}

/// <summary>Reads what bots write about their files.</summary>
internal static partial class FileOffers
{
    /// <summary>The most text that is read from a list. A small zip file can hold far more than it seems.</summary>
    internal const int MostText = 64 * 1024 * 1024;

    /// <summary>The most files that are taken from one list.</summary>
    internal const int MostFiles = 90_000;

    private const int LongestName = 300;

    /// <summary>
    /// The offer in what someone wrote, or null. Only their own files count: with another nick in it,
    /// anyone could make the user ask someone else for something.
    /// </summary>
    public static FileOffer? Said(string line, string sender, bool isPrivate) =>
        Read(line, sender, isFromList: isPrivate) is { } offer && offer.Bot.Equals(sender, StringComparison.OrdinalIgnoreCase) ? offer : null;

    /// <summary>
    /// The offer in a line, or null. In a channel, people type a bot's trigger to ask for a file, so
    /// one counts there only with the details that a bot adds.
    /// </summary>
    public static FileOffer? Read(string line, string sender, bool isFromList)
    {
        if (line.Length > 1000)
        {
            return null;
        }

        var text = FormattedText.Strip(line).Trim();
        if (Pack().Match(text) is { Success: true } pack && Name(pack.Groups["name"].Value) is { } packed)
        {
            return !int.TryParse(pack.Groups["number"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number == 0 ? null : new(sender, number, packed, Size(pack.Groups["size"].Value), $"xdcc send #{number.ToString(CultureInfo.InvariantCulture)}", IsToChannel: false);
        }

        if (Trigger().Match(text) is { Success: true } trigger && Name(trigger.Groups["name"].Value) is { } named)
        {
            var bot = trigger.Groups["bot"].Value;
            var isDetailed = trigger.Groups["info"].Success;
            return !isDetailed && !(isFromList && HasEnding().IsMatch(named)) ? null
                : new(bot, 0, named, Size(trigger.Groups["size"].Value), $"!{bot} {named}", IsToChannel: true);
        }

        return null;
    }

    /// <summary>Every offer in a list that a bot sent: a text, or a zip file with texts. It is cut when there is more than anyone needs.</summary>
    /// <param name="takes">Whether an offer counts, or null for all of them.</param>
    public static async Task<(IReadOnlyList<FileOffer> Offers, bool IsCut)> ReadListAsync(string path, string sender, int most = MostFiles, Func<FileOffer, bool>? takes = null, CancellationToken cancellation = default)
    {
        var all = new OrderedDictionary<string, FileOffer>(StringComparer.OrdinalIgnoreCase);
        var isCut = false;
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
        var left = MostText;
        async Task ReadAsync(Stream stream)
        {
            var bytes = new byte[65536];
            using var text = new MemoryStream();
            while (left > 0 && await stream.ReadAsync(bytes.AsMemory(0, Math.Min(bytes.Length, left)), cancellation) is > 0 and var count)
            {
                left -= count;
                text.Write(bytes, 0, count);
            }

            isCut = left == 0 && await stream.ReadAsync(bytes.AsMemory(0, 1), cancellation) > 0;
            text.Position = 0;

            // Older lists aren't in UTF-8.
            var isUtf8 = System.Text.Unicode.Utf8.IsValid(text.GetBuffer().AsSpan(0, (int)text.Length));
            using var reader = new StreamReader(text, isUtf8 ? Encoding.UTF8 : CodePagesEncodingProvider.Instance.GetEncoding(1252)!);
            while (await reader.ReadLineAsync(cancellation) is { } line)
            {
                if (Read(line, sender, isFromList: true) is not { } offer || takes?.Invoke(offer) == false)
                {
                    continue;
                }

                if (all.Count >= most && !all.ContainsKey(offer.Key))
                {
                    isCut = true;
                    return;
                }

                all[offer.Key] = offer;
            }
        }

        if (Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            await using var zip = await ZipArchive.CreateAsync(file, ZipArchiveMode.Read, leaveOpen: true, entryNameEncoding: null, cancellation);
            foreach (var entry in zip.Entries.Where(e => e.Name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)))
            {
                if (isCut || left == 0)
                {
                    isCut = true;
                    break;
                }

                await using var stream = await entry.OpenAsync(cancellation);
                await ReadAsync(stream);
            }
        }
        else
        {
            await ReadAsync(file);
        }

        return ([.. all.Values], isCut);
    }

    /// <summary>
    /// A name as it changes on the way: spaces become underscores, and what can't be in the name of a file
    /// is left out. Anything else, such as another ending, is another file.
    /// </summary>
    public static bool IsSame(string one, string other)
    {
        static string Plain(string name) => string.Join('_', string.Concat(name.Where(c => !":*?\"<>|/\\".Contains(c, StringComparison.Ordinal))).ToUpperInvariant().Split([' ', '_'], StringSplitOptions.RemoveEmptyEntries));
        return Plain(one) is { Length: > 0 } plain && plain == Plain(other);
    }

    /// <summary>The numbers in something like "3, 5-8", or null when it isn't that.</summary>
    public static IReadOnlyList<int>? Numbers(string text)
    {
        const int Most = 500;
        var all = new List<int>();
        foreach (var part in text.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            var ends = part.Split('-').Select(p => p.TrimStart('#')).ToArray();
            if (ends.Length > 2 || !ends.All(e => int.TryParse(e, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and < 1_000_000))
            {
                return null;
            }

            var (from, to) = (int.Parse(ends[0], CultureInfo.InvariantCulture), int.Parse(ends[^1], CultureInfo.InvariantCulture));
            if (to < from || to - from >= Most)
            {
                return null;
            }

            all.AddRange(Enumerable.Range(from, to - from + 1));
        }

        return all.Count is > 0 and <= Most ? [.. all.Distinct()] : null;
    }

    private static string? Name(string name)
    {
        name = string.Concat(name.Where(c => !char.IsControl(c))).Trim().Trim('"');
        return name.Length is > 0 and <= LongestName ? name : null;
    }

    private static string Size(string size) => size.Replace(" ", "", StringComparison.Ordinal).TrimStart('<', '>');

    [GeneratedRegex(@"^#\s?(?<number>[0-9]{1,6})\s+[0-9]+\s?x\s+\[\s*(?<size>[<>]?\s*[0-9.,]+\s?[KMGT]?i?B?)\s*\]\s+(?<name>\S.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pack();

    [GeneratedRegex(@"^!(?<bot>[^\s!]+)\s+(?<name>\S.*?)(?<info>\s+:{2,}\s*INFO\s*:{2,}\s*(?<size>[0-9.,]+\s?[KMGT]?i?B?(?![\w])|)[^:]*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Trigger();

    [GeneratedRegex(@"\.\w{2,5}$", RegexOptions.CultureInvariant)]
    private static partial Regex HasEnding();
}
