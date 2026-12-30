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

using System.Collections.Specialized;
using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Irc;

namespace SystemInfo;

/// <summary>Short commands for what is asked for most: the network, drives, memory, screens and AppleCat itself.</summary>
public sealed partial class SystemInfoPlugin
{
    private AppUsage? _usage;
    private ChatApp? _app;
    private Extension _applecat = null!;

    private void AddFigures(Extension applecat)
    {
        (_app, _applecat) = (applecat.App, applecat);
        const string Me = ". With -me, only you get it";
        applecat.AddCommand(
            "netstats", "[applecat] [-me]", "Tells how much the network received and sent since the computer was started, and how fast it does now. applecat tells how much of it was IRC" + Me,
            NetworkFiguresAsync, static (_, words) => words.Count == 1 ? ["applecat", "-me"] : ["-me"]);
        applecat.AddCommand(
            "appstats", "[-me]", "Tells how long AppleCat has been open and what it used, now and in all" + Me,
            c => TellOnlyAsync(c, "appstats", "[AppleCat has been open for $appuptime][, was opened $appruns][ and was open for $appruntime in all][. It uses $appmemory of memory][, at most $apppeak][, and took $appcpu of processor time][. IRC since it was opened: $apptraffic][. In all: $apptrafficall]"), OnlyMe);
        if (!IsMac)
        {
            applecat.AddCommand("apps", "[-me]", "Tells which programs you have open" + Me, c => TellOnlyAsync(c, "apps", "Open programs: [$apps]"), OnlyMe);
        }

        applecat.AddCommand("diskspace", "[-me]", "Tells how much is free on each drive of this computer" + Me, c => TellOnlyAsync(c, "diskspace", "Free space: [$drivespace]"), OnlyMe);
        applecat.AddCommand("sysmem", "[-me]", "Tells how much of the computer's memory is in use" + Me, c => TellOnlyAsync(c, "sysmem", "Memory: [$memoryused of $memory in use ($memoryload)][, $memoryfree free]"), OnlyMe);
        applecat.AddCommand("screens", "[-me]", "Tells how large your screens are" + Me, c => TellOnlyAsync(c, "screens", "Screens: [$screens]"), OnlyMe);
    }

    private static IEnumerable<string> OnlyMe(Conversation where, IReadOnlyList<string> words) => ["-me"];

    private async Task<bool> NetworkFiguresAsync(CommandCall c)
    {
        var (words, isOnlyMe) = Read(c.Rest);
        if (words is [])
        {
            return await TellAsync(c, isOnlyMe, "Network traffic since the computer was started $uptime ago: [$adaptertraffic][. Now $bandwidth]");
        }

        if (words is not [var word] || !word.Equals("applecat", StringComparison.OrdinalIgnoreCase))
        {
            c.App.Announcer.Answer("Usage: /netstats, or /netstats applecat");
            return false;
        }

        // Which networks these are is nobody else's business.
        var networks = c.App.Networks.Where(n => n.Moved.LinesReceived > 0).ToList();
        if (networks is [])
        {
            c.App.Announcer.Answer("Nothing has come from an IRC network yet");
            return false;
        }

        foreach (var network in networks)
        {
            c.Show($"{network.Title}: {Written(network.Moved)}, {WrittenLines(network.Moved)}");
        }

        return await TellAsync(c, isOnlyMe, "IRC traffic since AppleCat was opened $appuptime ago: [$apptraffic][, $applines][, about $applinerate a minute][. In all: $apptrafficall][, $applinesall]");
    }

    /// <summary>For a command that takes nothing but -me. With anything else nobody is told, since it may have been meant to be that.</summary>
    private async Task<bool> TellOnlyAsync(CommandCall c, string name, string format)
    {
        var (words, isOnlyMe) = Read(c.Rest);
        if (words.Count > 0)
        {
            c.App.Announcer.Answer($"Usage: /{name} [-me]");
            return false;
        }

        return await TellAsync(c, isOnlyMe, format);
    }

    /// <summary>Works out the parts apart from the window, since some take a moment to measure.</summary>
    private async Task<bool> TellAsync(CommandCall c, bool isOnlyMe, string format)
    {
        var values = await MeasureAsync(format);
        if (values.All(v => v.Value.Length == 0 || v.Key is "uptime" or "appuptime"))
        {
            c.App.Announcer.Answer("This computer doesn't tell that");
            return false;
        }

        return await _applecat.TellAsync(c.Conversation, Fill(format, values), isOnlyMe);
    }

    /// <summary>Puts the values in, and leaves out what is in brackets when it has an empty one. A $ in a value is only text.</summary>
    internal static string Fill(string format, IReadOnlyDictionary<string, string> values)
    {
        string Put(string text) => System.Text.RegularExpressions.Regex.Replace(text, @"\$(\w+)", m => values.GetValueOrDefault(m.Groups[1].Value, ""));
        var filled = System.Text.RegularExpressions.Regex.Replace(
            format, @"\[([^\]]*)\]",
            m => System.Text.RegularExpressions.Regex.Matches(m.Groups[1].Value, @"\$(\w+)").Any(v => values.GetValueOrDefault(v.Groups[1].Value, "").Length == 0) ? "" : m.Groups[1].Value);
        return Put(filled).Replace("$", "$$", StringComparison.Ordinal);
    }

    // ---- AppleCat's own.

    // The window changes the list. A measurement on another thread needs one view of both parts.
    private readonly Lock _traffic = new();
    private ChatNetwork[] _networks = [];
    private IrcTraffic _removed;

    private void NetworksChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        lock (_traffic)
        {
            var current = _app!.Networks;
            _removed = AppUsage.Sum([_removed, .. _networks.Except(current).Select(n => n.Moved)]);
            _networks = [.. current];
        }
    }

    private IrcTraffic AppTraffic()
    {
        lock (_traffic)
        {
            return AppUsage.Sum([_removed, .. _networks.Select(n => n.Moved)]);
        }
    }

    /// <summary>Of all times that AppleCat was open, with this one.</summary>
    private IrcTraffic AllTraffic() => _usage?.AllTraffic ?? default;

    /// <summary>None in the first minute, which says nothing yet.</summary>
    private string LineRate() => _usage?.Now is { TotalMinutes: >= 1 } open && AppTraffic().LinesReceived is > 0 and var lines
        ? (lines / open.TotalMinutes is var rate && rate >= 10 ? Math.Round(rate).ToString(System.Globalization.CultureInfo.InvariantCulture) : rate.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)) + " lines" : "";

    private string Written(IrcTraffic t) => t.LinesReceived + t.LinesSent == 0 ? "" : $"{Moved(t.BytesReceived)} received, {Moved(t.BytesSent)} sent";

    private static string WrittenLines(IrcTraffic t) => t.LinesReceived + t.LinesSent == 0 ? "" : $"{Phrases.Count(t.LinesReceived, "line")} received, {Phrases.Count(t.LinesSent, "line")} sent";

    private string Moved(long bytes) => Phrases.Size(bytes, _sizes() switch { "GB1000" => SizeStyle.Thousands, "GiB" => SizeStyle.Binary, _ => SizeStyle.Windows });

    // ---- The network, by what connects it.

    private string AdapterTraffic() => string.Join("; ", Online().GroupBy(Kind).Select(g =>
    {
        var all = g.Select(n => n.GetIPStatistics()).ToList();
        return $"{g.Key} {Moved(all.Sum(s => s.BytesReceived))} received, {Moved(all.Sum(s => s.BytesSent))} sent";
    }));
}
