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

using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace AiUsage;

/// <summary>
/// How much of a Claude plan is used. Claude Code keeps what it knew last in its settings, and looks
/// again when it is asked for its usage. Its extension plain-usage can keep it in a file as well.
/// </summary>
/// <param name="shared">The file of plain-usage.</param>
/// <param name="settings">The settings of Claude Code, of which nothing else is looked at.</param>
/// <param name="ask">Has Claude Code look again, and tells whether it may be asked another time.</param>
internal sealed class ClaudeLimits(string shared, string settings, Func<bool> ask)
{
    /// <summary>What is known counts as new for this long, and Claude Code is not asked again before.</summary>
    private static readonly TimeSpan _fresh = TimeSpan.FromMinutes(10);

    /// <summary>What was known this long before the last answer is too old to tell.</summary>
    private static readonly TimeSpan _old = TimeSpan.FromHours(1);
    private static readonly string[] _kinds = ["five_hour", "seven_day"];
    private DateTimeOffset _askedAt;
    private bool _mayAsk = true;

    public List<Limit> Read(DateTimeOffset now, DateTimeOffset usedAt, bool mayAsk)
    {
        var known = Known();
        if (mayAsk && _mayAsk && known.At < now - _fresh && known.At < usedAt && _askedAt < now - _fresh)
        {
            _askedAt = now;
            _mayAsk = ask();
            known = Known();
        }

        return known.At < usedAt - _old ? [] : [.. known.Limits.Where(l => l.Resets > now).OrderBy(l => l.Resets)];
    }

    private (DateTimeOffset At, List<Limit> Limits) Known() => Shared() is var one && Kept() is var other && one.At >= other.At ? one : other;

    private (DateTimeOffset At, List<Limit> Limits) Shared() => Read(shared, static all =>
        (all.In("savedAt").Time(), all.In("limits") is not { ValueKind: JsonValueKind.Array } known ? []
            : [.. known.EnumerateArray().Select(l => (JsonElement?)l).SelectMany(l => Named(l.In("kind").Text(), l.In("percentUsed").Fraction(), l.In("resetsAt").Time()))]));

    private (DateTimeOffset At, List<Limit> Limits) Kept() => Read(settings, static all =>
    {
        var kept = all.In("cachedUsageUtilization");

        // It can be from before the user logged in as someone else.
        var (whose, user) = (kept.In("accountUuid").Text(), all.In("oauthAccount").In("accountUuid").Text());
        return whose != user || kept.In("fetchedAtMs").Number() is not (> 0 and < 253_402_300_799_999 and var at) ? (null, [])
            : (DateTimeOffset.FromUnixTimeMilliseconds(at), [.. _kinds.SelectMany(kind =>
                kept.In("utilization").In(kind) is var its ? Named(kind, its.In("utilization").Fraction(), its.In("resets_at").Time()) : [])]);
    });

    private static IEnumerable<Limit> Named(string kind, double? percent, DateTimeOffset? resets)
    {
        var name = kind switch { "five_hour" => "the 5-hour limit", "seven_day" => "this week's limit", _ => "" };
        return name.Length > 0 && percent is { } used && resets is not null ? [new Limit(name, used, resets)] : [];
    }

    /// <summary>A file can be missing, or half written.</summary>
    private static (DateTimeOffset At, List<Limit> Limits) Read(string file, Func<JsonElement?, (DateTimeOffset? At, List<Limit> Limits)> read)
    {
        try
        {
            if (Json.TryParse(File.ReadAllBytes(file), out var document))
            {
                using (document)
                {
                    var (at, limits) = read(document.RootElement);
                    return (at ?? DateTimeOffset.MinValue, limits);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }

        return (DateTimeOffset.MinValue, []);
    }
}

/// <summary>Asks Claude Code for its usage, which takes no tokens.</summary>
internal static class ClaudeCommand
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(20);

    /// <summary>
    /// It loads nothing of the user's and has no tools. A version that is too old for that says so and
    /// ends. Should one take the command for a question, a small model answers, and it isn't asked again.
    /// </summary>
    private static readonly string[] _arguments =
        ["-p", "/usage", "--safe-mode", "--strict-mcp-config", "--tools", "", "--model", "haiku", "--output-format", "json", "--no-session-persistence"];

    public static bool Ask(string home) => Find(home) is { } file && Run(file, home, _patience);

    /// <summary>Only from folders with a whole path, so that no file from where AppleCat was started is run.</summary>
    private static string? Find(string home)
    {
        string[] names = OperatingSystem.IsWindows() ? ["claude.exe", "claude.cmd"] : ["claude"];
        return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Append(Path.Combine(home, ".local", "bin")).Where(Path.IsPathFullyQualified)
            .SelectMany(folder => names.Select(name => Path.Combine(folder, name))).FirstOrDefault(File.Exists);
    }

    /// <summary>Tells whether it may be asked again.</summary>
    internal static bool Run(string file, string folder, TimeSpan patience)
    {
        var start = new ProcessStartInfo(file, _arguments)
        {
            WorkingDirectory = folder,
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        try
        {
            using var process = Process.Start(start);
            if (process is null)
            {
                return false;
            }

            process.StandardInput.Close();
            var said = process.StandardOutput.ReadToEndAsync();
            _ = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(patience) || !said.Wait(patience))
            {
                process.Kill(entireProcessTree: true);
                return true;
            }

            if (!Json.TryParse(Encoding.UTF8.GetBytes(said.Result), out var document))
            {
                return false;
            }

            using (document)
            {
                JsonElement? all = document.RootElement;
                return all.In("num_turns") is not null && all.In("num_turns").Number() == 0;
            }
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException or AggregateException)
        {
            return false;
        }
    }
}
