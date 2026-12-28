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

using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Irc;

namespace SystemInfo;

/// <summary>Short commands for what is asked for most: the network, drives, memory, screens and AppleCat itself.</summary>
public sealed partial class SystemInfoPlugin
{
    private AppUsage? _usage;
    private ChatApp? _app;

    private void AddFigures(Extension applecat)
    {
        _app = applecat.App;
        const string Me = ". With -me, only you hear it";
        applecat.AddCommand(
            "netstats", "[applecat] [-me]", "Tells how much the network received and sent since the computer was started, and how fast it does now. applecat tells how much of it was IRC" + Me,
            NetworkFiguresAsync, static (_, words) => words.Count == 1 ? ["applecat", "-me"] : ["-me"]);
        applecat.AddCommand(
            "appstats", "[-me]", "Tells how long AppleCat has been open, how often it was, and what it used" + Me,
            c => TellAsync(c, "[AppleCat has been open for $appuptime][, was opened $appruns][ and was open for $appruntime in all][. It uses $appmemory of memory][, and IRC took $apptraffic since it was opened]"), OnlyMe);
        applecat.AddCommand("diskspace", "[-me]", "Tells how much is free on each drive of this computer" + Me, c => TellAsync(c, "Free space: [$drivespace]"), OnlyMe);
        applecat.AddCommand("sysmem", "[-me]", "Tells how much of the computer's memory is in use" + Me, c => TellAsync(c, "Memory: [$memoryused of $memory in use ($memoryload)][, $memoryfree free]"), OnlyMe);
        applecat.AddCommand("screens", "[-me]", "Tells how large your screens are" + Me, c => TellAsync(c, "Screens: [$screens]"), OnlyMe);
    }

    private static IEnumerable<string> OnlyMe(Conversation where, IReadOnlyList<string> words) => ["-me"];

    private async Task<bool> NetworkFiguresAsync(CommandCall c)
    {
        var words = c.Rest.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !w.Equals("-me", StringComparison.OrdinalIgnoreCase)).ToList();
        if (words is [])
        {
            return await TellAsync(c, "Network traffic since the computer was started $uptime ago: [$adaptertraffic][. Now $bandwidth]");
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

        return await TellAsync(c, "IRC traffic since AppleCat was opened $appuptime ago: [$apptraffic][, $applines]");
    }

    /// <summary>Works out the parts apart from the window, since some take a moment to measure.</summary>
    private async Task<bool> TellAsync(CommandCall c, string format)
    {
        var known = System.Text.RegularExpressions.Regex.Matches(format, @"\$(\w+)").Select(m => m.Groups[1].Value).ToHashSet();
        var values = await Task.Run(() => _parts.Where(p => known.Contains(p.Name)).ToDictionary(p => p.Name, Try));
        if (values.All(v => v.Value.Length == 0 || v.Key is "uptime" or "appuptime"))
        {
            c.App.Announcer.Answer("This computer doesn't tell that");
            return false;
        }

        return await c.TellAsync(Fill(format, values));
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

    private IrcTraffic AppTraffic() => (_app?.Networks ?? []).Select(n => n.Moved)
        .Aggregate(default(IrcTraffic), (a, b) => new(a.LinesReceived + b.LinesReceived, a.BytesReceived + b.BytesReceived, a.LinesSent + b.LinesSent, a.BytesSent + b.BytesSent));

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
