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
using System.Reflection;
using System.Text;
using AiUsage;
using AppleCat.Core;
using AppleCat.Core.Tests;
using Microsoft.Extensions.Time.Testing;

namespace AppleCat.Plugins.Tests;

/// <summary>All of it with made-up files, and never those of the tools on this computer.</summary>
public sealed class AiUsageTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-test-").FullName;

    /// <summary>Noon where the test runs, so that no hour here is on another day.</summary>
    private readonly DateTimeOffset _now = new(DateTime.Today.AddHours(12));

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static string Text(DateTimeOffset time) => time.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);

    private static string Claude(DateTimeOffset time, string id, int output, string model = "claude-opus-5-6", int input = 100, int repeated = 5000) =>
        $$$$"""{"type":"assistant","timestamp":"{{{{Text(time)}}}}","message":{"id":"{{{{id}}}}","model":"{{{{model}}}}","usage":{"input_tokens":{{{{input}}}},"cache_creation_input_tokens":0,"cache_read_input_tokens":{{{{repeated}}}},"output_tokens":{{{{output}}}}}}}""" + "\n";

    private static string Model(string name) => $$$"""{"type":"turn_context","payload":{"model":"{{{name}}}"}}""" + "\n";

    private static string Codex(DateTimeOffset time, int all, int last, string limits = "null") =>
        $$$"""{"type":"event_msg","timestamp":"{{{Text(time)}}}","payload":{"type":"token_count","info":{"total_token_usage":{"input_tokens":{{{all}}},"cached_input_tokens":0,"output_tokens":0},"last_token_usage":{"input_tokens":{{{last}}},"cached_input_tokens":0,"output_tokens":0}},"rate_limits":{{{limits}}}}}""" + "\n";

    private static string Primary(int percent, int minutes, DateTimeOffset resets) =>
        $$$"""{"primary":{"used_percent":{{{percent}}},"window_minutes":{{{minutes}}},"resets_at":{{{resets.ToUnixTimeSeconds()}}}},"secondary":null}""";

    private string Write(string name, string text, DateTimeOffset? at = null)
    {
        var file = Path.Combine(_folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.AppendAllText(file, text);
        File.SetLastWriteTimeUtc(file, (at ?? _now).UtcDateTime);
        return file;
    }

    private string Limits => Path.Combine(_folder, "limits.json");

    private string Settings => Path.Combine(_folder, "settings.json");

    private ClaudeLimits Plan() => new(Limits, Settings);

    [Fact]
    public void Each_answer_of_Claude_Code_counts_once_and_only_today()
    {
        var claude = new ClaudeCode(_folder, Plan());
        Assert.Null(claude.Read(_now));
        Write("projects/a/1.jsonl", Claude(_now.AddDays(-1), "old", 900_000) + "not json \"usage\"\n{\"type\":\"user\",\"message\":\"usage\"}\n"
            + Claude(_now.AddHours(-2), "one", 10) + Claude(_now.AddHours(-2), "one", 400) + Claude(_now.AddMinutes(-1), "none", 0, "<synthetic>"));

        // Going on with a conversation writes down again what was in it.
        Write("projects/a/b/2.jsonl", Claude(_now.AddHours(-2), "one", 400) + Claude(_now.AddHours(-1), "two", 300, "claude-haiku-5-5-20260101"));
        var usage = claude.Read(_now)!;
        Assert.Equal(("Claude Code", "Haiku 5.5", 900, 10_000), (usage.Agent, usage.Model, usage.Tokens, usage.Repeated));
        Assert.Equal(_now.AddHours(-1), usage.UsedAt);
        Assert.Empty(usage.Limits);

        // Half a line waits for the rest of it.
        var line = Claude(_now, "three", 1000);
        Write("projects/a/1.jsonl", line[..50]);
        Assert.Equal(900, claude.Read(_now)!.Tokens);
        Write("projects/a/1.jsonl", line[50..]);
        Assert.Equal((2000, "Opus 5.6"), (claude.Read(_now)!.Tokens, claude.Read(_now)!.Model));

        // Tomorrow begins with nothing, and in a week it isn't used any more.
        Assert.Equal(0, claude.Read(_now.AddDays(1))!.Tokens);
        Assert.Null(claude.Read(_now.AddDays(8)));
    }

    [Fact]
    public void Limits_of_Claude_Code_are_told_until_they_start_again()
    {
        Write("projects/a/1.jsonl", Claude(_now, "one", 10));
        var claude = new ClaudeCode(_folder, Plan());
        File.WriteAllText(Limits, $$"""{"savedAt":"{{Text(_now)}}","limits":[{"kind":"seven_day","percentUsed":49.4,"resetsAt":"{{Text(_now.AddDays(5))}}"},{"kind":"five_hour","percentUsed":12,"resetsAt":"{{Text(_now.AddHours(2))}}"},{"kind":"new","percentUsed":1,"resetsAt":"{{Text(_now.AddHours(1))}}"},{"kind":"five_hour"}]}""");
        Assert.Equal("12% of the 5-hour limit and 49% of this week's limit", Words.Of(claude.Read(_now)!.Limits));
        Assert.Equal("49% of this week's limit", Words.Of(claude.Read(_now.AddHours(3))!.Limits));
        File.WriteAllText(Limits, "{\"limits\":[{");
        Assert.Empty(claude.Read(_now)!.Limits);
    }

    private string Kept(DateTimeOffset at, int percent, string whose = "me") =>
        $$$$$"""{"oauthAccount":{"accountUuid":"me"},"cachedUsageUtilization":{"fetchedAtMs":{{{{{at.ToUnixTimeMilliseconds()}}}}},"accountUuid":"{{{{{whose}}}}}","utilization":{"five_hour":{"utilization":0,"resets_at":null},"seven_day":{"utilization":{{{{{percent}}}}},"resets_at":"{{{{{Text(_now.AddDays(5))}}}}}"}}}}""";

    [Fact]
    public void Old_limits_and_those_of_another_account_arent_told()
    {
        var plan = Plan();
        string Told(DateTimeOffset now, DateTimeOffset usedAt) => Words.Of(plan.Read(now, usedAt));
        Assert.Equal("", Told(_now, _now));
        File.WriteAllText(Settings, Kept(_now.AddMinutes(-5), 20));
        Assert.Equal("20% of this week's limit", Told(_now, _now));
        File.WriteAllText(Settings, Kept(_now.AddHours(-5), 30));
        Assert.Equal("30% of this week's limit", Told(_now, _now.AddHours(-6)));
        Assert.Equal("", Told(_now, _now));
        File.WriteAllText(Settings, Kept(_now, 40, "other"));
        Assert.Equal("", Told(_now, _now));

        // The newest of the two files counts.
        File.WriteAllText(Settings, Kept(_now, 60));
        File.WriteAllText(Limits, $$"""{"savedAt":"{{Text(_now.AddMinutes(1))}}","limits":[{"kind":"seven_day","percentUsed":61,"resetsAt":"{{Text(_now.AddDays(5))}}"}]}""");
        Assert.Equal("61% of this week's limit", Told(_now, _now));
    }

    [Fact]
    public void Codex_counts_what_each_conversation_took_today()
    {
        var codex = new Codex(_folder);
        Assert.Null(codex.Read(_now));

        // Begun yesterday. The same count can be written twice.
        Write("sessions/1.jsonl", Model("gpt-6-luna") + Codex(_now.AddDays(-1), 5000, 5000) + Codex(_now.AddHours(-3), 5600, 600) + Codex(_now.AddHours(-3), 5600, 600));

        // Goes on from another conversation, so its first total has what that took.
        Write("sessions/2.jsonl", Model("gpt-6-luna") + Codex(_now.AddHours(-2), 9000, 200, Primary(40, 10080, _now.AddDays(3))));
        var usage = codex.Read(_now)!;
        Assert.Equal(("Codex", "gpt-6-luna", 800, "40% of this week's limit"), (usage.Agent, usage.Model, usage.Tokens, Words.Of(usage.Limits)));
        Assert.Equal(800, codex.Read(_now)!.Tokens);
        Assert.Empty(codex.Read(_now.AddDays(4))!.Limits);
    }

    [Theory]
    [InlineData(300, "the 5-hour limit")]
    [InlineData(10080, "this week's limit")]
    [InlineData(43200, "this month's limit")]
    [InlineData(4320, "the 3-day limit")]
    [InlineData(7, "the limit")]
    public void Limits_of_Codex_are_named_by_their_length(int minutes, string name)
    {
        Write("sessions/1.jsonl", Codex(_now, 1, 1, Primary(100, minutes, _now.AddDays(1))));
        Assert.Equal("100% of " + name, Words.Of(new Codex(_folder).Read(_now)!.Limits));
    }

    /// <summary>Longer than what is read at once, with letters of several bytes in it.</summary>
    [Fact]
    public void Long_lines_are_read_whole()
    {
        var text = new string('\u00E9', 1_500_000);
        Write("a.jsonl", $"short\n{text}\nlast\nhalf");
        List<string> seen = [];
        var lines = new NewLines(_folder);
        void Read() => lines.Read(_now, _now, (_, line) => seen.Add(Encoding.UTF8.GetString(line.Span)), _ => seen.Add("again"));
        Read();
        Assert.Equal(["short", text, "last"], seen);
        seen.Clear();
        Write("a.jsonl", " more\n");
        Read();
        Assert.Equal(["half more"], seen);
        seen.Clear();
        File.Delete(Path.Combine(_folder, "a.jsonl"));
        Write("a.jsonl", "new\n");
        Read();
        Assert.Equal(["again", "new"], seen);
    }

    /// <summary>A line that nothing with numbers can be is passed over, and what comes after it is read.</summary>
    [Fact]
    public void A_line_without_end_is_passed_over()
    {
        Write("a.jsonl", "first\n" + new string('a', 70 << 20) + "\nlast\n");
        List<string> seen = [];
        new NewLines(_folder).Read(_now, _now, (_, line) => seen.Add(Encoding.UTF8.GetString(line.Span)), _ => seen.Add("again"));
        Assert.Equal(["first", "last"], seen);
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(950, "950")]
    [InlineData(12_430, "12.4K")]
    [InlineData(999_960, "1M")]
    [InlineData(3_140_000, "3.1M")]
    public void Tokens_are_written_short(long tokens, string text) => Assert.Equal(text, Words.Of(tokens));

    [Theory]
    [InlineData("claude-opus-5-6", "Opus 5.6")]
    [InlineData("claude-haiku-5-5-20260101", "Haiku 5.5")]
    [InlineData("claude-fable-5", "Fable 5")]
    [InlineData("claude-", "claude-")]
    [InlineData("gpt-6-luna", "gpt-6-luna")]
    [InlineData("", "")]
    public void Models_are_named_as_people_do(string id, string name) => Assert.Equal(name, Words.Model(id));

    [Fact]
    public void Lengths_of_time_are_in_words() => Assert.Equal(["a moment", "1 minute", "59 minutes", "1 hour", "23 hours", "5 days"],
        new[] { 0.5, 1, 59.9, 60, 1439, 7300 }.Select(m => Words.Of(TimeSpan.FromMinutes(m))));

    /// <summary>All of it against a server that is part of the test.</summary>
    [Fact]
    public void It_is_told_when_asked_and_announced_only_where_wanted_and_while_working() => OneThread.Run(async () =>
    {
        Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", Path.Combine(_folder, "claude"));
        Environment.SetEnvironmentVariable("CODEX_HOME", Path.Combine(_folder, "codex"));
        HashSet<string> open = ["codex", "claude"];
        try
        {
            var clock = new FakeTimeProvider(_now);
            using var server = new ScriptedServer();
            await using var t = new TestApp(server.Config("#a", "#b"), clock: clock, folder: Path.Combine(_folder, "data")) { Server = server };
            var it = PluginTests.Install(t, typeof(AiUsagePlugin), _folder);

            // AppleCat loads a copy of its own, and what is really open here mustn't count.
            foreach (var copy in AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name == "AiUsage"))
            {
                copy.GetType(typeof(AiUsagePlugin).FullName!)!.GetProperty(nameof(AiUsagePlugin.IsRunning), BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, (Func<string, bool>)open.Contains);
            }
            var connecting = t.Network.ConnectAsync();
            await server.Accept();
            await server.Expect("JOIN");
            await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :me ann", ":s 366 me #a :End", ":me!u@h JOIN #b", ":s 353 me = #b :me ann", ":s 366 me #b :End");
            await connecting;
            await t.Until(() => t.Network.Find("#a") is { IsIn: true } && t.Network.Find("#b") is { IsIn: true }, "the channels");
            var channel = t.Conversation("#a");
            t.App.Current = channel;
            Task<bool> Type(string text) => Commands.TypedAsync(t.App, channel, text);
            int Sent() => t.App.Conversations.Sum(c => c.Lines.Count(l => l.Kind == LineKind.Action));

            // Nothing was used yet.
            Assert.False(await Type("/aiusage"));
            Assert.Equal("! The AI tool that is open wasn't used in the last 7 days", t.Listener.Said[^1]);
            Assert.False(await Type("/aiusage list"));

            Write("claude/projects/a/1.jsonl", Claude(_now.AddHours(-1), "one", 1100));
            Write("codex/sessions/1.jsonl", Model("gpt-6-luna") + Codex(_now, 2500, 2500, Primary(40, 10080, _now.AddDays(3).AddMinutes(1))));
            Assert.True(await Type("/aiusage -me"));
            Assert.Equal("! me is using Codex with gpt-6-luna, 40% of this week's limit, 2.5K tokens today", t.Listener.Said[^1]);
            Assert.True(await Type("/aiusage claude -me"));
            Assert.StartsWith("! me is using Claude Code with Opus 5.6", t.Listener.Said[^1], StringComparison.Ordinal);
            Assert.EndsWith("1.2K tokens today", t.Listener.Said[^1], StringComparison.Ordinal);
            Assert.Equal("Codex, 3 days", Variables.Fill("$aiagent, $aireset", t.Network));
            Assert.True(await Type("/set AiUsage.tool claude"));
            Assert.Equal("Claude Code", Variables.Fill("$aiagent", t.Network));
            Assert.True(await Type("/set AiUsage.tool auto"));
            Assert.True(await Type("/aiusage list"));
            Assert.Equal("! 2 AI tools listed", t.Listener.Said[^1]);
            Assert.Contains(channel.Lines, l => l.Text == "Codex: gpt-6-luna, 40% of this week's limit, 2.5K tokens today, used just now");
            Assert.False(await Type("/aiusage nothing"));

            // Without one that is open, only the user is told so.
            open.Clear();
            Assert.False(await Type("/aiusage"));
            Assert.Equal("! Neither Codex nor Claude Code is open", t.Listener.Said[^1]);
            open.Add("claude");
            Assert.False(await Type("/aiusage codex"));
            Assert.Equal("! Codex isn't open", t.Listener.Said[^1]);
            Assert.True(await Type("/aiusage -me"));
            Assert.StartsWith("! me is using Claude Code", t.Listener.Said[^1], StringComparison.Ordinal);
            open.Add("codex");
            Assert.True(await Type("/aiusage -me"));
            Assert.All(it.OwnSettings, s => Assert.Null(it.WhyNot(s, s.Usual)));

            // Nobody else heard any of it, and nothing is announced until that is turned on.
            async Task Pass(TimeSpan time)
            {
                for (var end = clock.GetUtcNow() + time; clock.GetUtcNow() < end;)
                {
                    clock.Advance(TimeSpan.FromSeconds(30));
                    t.App.Tick();
                    await Task.Delay(20);
                }
            }

            await Pass(TimeSpan.FromMinutes(2));
            Assert.Equal(0, Sent());

            // What messages and scripts have stays current by itself.
            Write("codex/sessions/2.jsonl", Model("gpt-6-sol") + Codex(clock.GetUtcNow(), 0, 0, Primary(40, 10080, _now.AddDays(3).AddMinutes(1))));
            await Pass(TimeSpan.FromMinutes(6));
            await t.Until(() => Variables.Fill("$aimodel", t.Network) == "gpt-6-sol", "the new model");
            Write("codex/sessions/1.jsonl", Codex(clock.GetUtcNow(), 2500, 0, Primary(40, 10080, _now.AddDays(3).AddMinutes(1))));
            Assert.True(await Type("/aiusage -me"));
            const string Told = "PRIVMSG #a :\u0001ACTION is using Codex with gpt-6-luna, 40% of this week's limit, 2.5K tokens today\u0001";
            Assert.True(await Type("/aiusage"));
            Assert.Equal(Told, await server.Expect("PRIVMSG"));

            // Once where it is wanted, and not again while nothing more is used.
            Assert.True(await Type("/aiusage auto on"));
            Assert.Equal("! Your AI usage is announced in #a while you work, at most every 60 minutes", t.Listener.Said[^1]);
            Assert.True(await Type("/aiusage auto list"));
            Assert.Equal("! Your AI usage is announced in 1 place", t.Listener.Said[^1]);
            await Pass(TimeSpan.FromMinutes(1));
            await t.Until(() => Sent() == 2, "the first announcement");
            await Pass(TimeSpan.FromMinutes(70));
            Assert.Equal(2, Sent());

            // After more work it is.
            Write("codex/sessions/1.jsonl", Codex(clock.GetUtcNow(), 3500, 1000));
            await Pass(TimeSpan.FromMinutes(2));
            await t.Until(() => Sent() == 3, "the second announcement");

            // Not again within the hour, though more is used.
            Write("codex/sessions/1.jsonl", Codex(clock.GetUtcNow(), 4500, 1000));
            await Pass(TimeSpan.FromMinutes(5));
            Assert.Equal(3, Sent());
            Assert.True(await Type("/aiusage auto off"));
            Write("codex/sessions/1.jsonl", Codex(clock.GetUtcNow().AddHours(1), 5500, 1000));
            await Pass(TimeSpan.FromMinutes(62));
            Assert.Equal(3, Sent());
            Assert.DoesNotContain(t.Conversation("#b").Lines, l => l.Kind == LineKind.Action);
        }
        finally
        {
            Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", null);
            Environment.SetEnvironmentVariable("CODEX_HOME", null);
        }
    });
}
