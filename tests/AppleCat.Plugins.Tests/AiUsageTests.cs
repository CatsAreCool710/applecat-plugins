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
[Collection(Apart.Folders)]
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

    private string Status => Path.Combine(_folder, "status.json");

    private ClaudeLimits Plan() => new(Limits, Settings, Status);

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
        Assert.Equal(("Claude Code", "Haiku 5.5", 900, 10_000), (usage.Agent, usage.Model, usage.Today.Count.Tokens, usage.Today.Count.Repeated));
        Assert.Equal((2, 500, "5.1K tokens"), (usage.Today.Answers, usage.Today.Count.Written - 200, Words.Context(usage with { Window = 0 })));
        Assert.Equal(_now.AddHours(-1), usage.UsedAt);
        Assert.Empty(usage.Limits);

        // Half a line waits for the rest of it.
        var line = Claude(_now, "three", 1000);
        Write("projects/a/1.jsonl", line[..50]);
        Assert.Equal(900, claude.Read(_now)!.Today.Count.Tokens);
        Write("projects/a/1.jsonl", line[50..]);
        Assert.Equal((2000, "Opus 5.6"), (claude.Read(_now)!.Today.Count.Tokens, claude.Read(_now)!.Model));

        // Tomorrow begins with nothing, and in a week it isn't used any more.
        Assert.Equal(0, claude.Read(_now.AddDays(1))!.Today.Count.Tokens);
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
        Assert.Equal(("Codex", "gpt-6-luna", 800, "40% of this week's limit"), (usage.Agent, usage.Model, usage.Today.Count.Tokens, Words.Of(usage.Limits)));
        Assert.Equal((800, 2, 2), (codex.Read(_now)!.Today.Count.Tokens, codex.Read(_now)!.Today.Answers, codex.Read(_now)!.Conversations));
        Assert.Empty(codex.Read(_now.AddDays(4))!.Limits);
    }

    /// <summary>Codex looks over its own work with another model, and records each answer besides the totals.</summary>
    [Fact]
    public void Codex_is_told_of_as_the_user_uses_it()
    {
        static string Record(DateTimeOffset time, string id, int input, int again, int output) =>
            $$$$"""{"type":"token_usage_record","timestamp":"{{{{Text(time)}}}}","payload":{"response_id":"{{{{id}}}}","usage":{"input_tokens":{{{{input}}}},"cached_input_tokens":{{{{again}}}},"output_tokens":{{{{output}}}},"reasoning_output_tokens":7}}}""" + "\n";
        static string Full(DateTimeOffset time, int tokens, string limits) =>
            $$$$$"""{"type":"event_msg","timestamp":"{{{{{Text(time)}}}}}","payload":{"type":"token_count","info":{"total_token_usage":{"input_tokens":1000,"cached_input_tokens":800,"output_tokens":50},"last_token_usage":{"input_tokens":1000,"cached_input_tokens":800,"output_tokens":50,"total_tokens":{{{{{tokens}}}}}},"model_context_window":200000},"rate_limits":{{{{{limits}}}}}}}""" + "\n";
        static string Turn(string model, string effort) => $$$$"""{"type":"turn_context","payload":{"model":"{{{{model}}}}","effort":"{{{{effort}}}}"}}""" + "\n";
        var plan = Primary(40, 10080, _now.AddDays(3))[..^1] + ",\"limit_id\":\"codex\",\"plan_type\":\"pro\"}";
        var own = Primary(5, 300, _now.AddHours(3))[..^1] + ",\"limit_id\":\"other\",\"plan_type\":\"pro\"}";
        Write("sessions/1.jsonl", """{"type":"session_meta","payload":{"source":"cli"}}""" + "\n" + Turn("gpt-6-luna", "high") + Record(_now.AddHours(-1), "a", 1000, 800, 50)
            + Full(_now.AddHours(-1), 50_000, plan) + Record(_now.AddHours(-1), "shortened", 300, 0, 20));
        Write("sessions/2.jsonl", """{"type":"session_meta","payload":{"source":{"subagent":{"other":"review"}}}}""" + "\n" + Turn("review", "low") + Record(_now, "b", 100, 0, 10) + Full(_now, 100, own).Replace("1000", "100", StringComparison.Ordinal).Replace("800", "0", StringComparison.Ordinal).Replace("50", "10", StringComparison.Ordinal));

        // Goes on from the first one, with a copy of what was in it.
        Write("sessions/3.jsonl", """{"type":"session_meta","payload":{"source":"cli"}}""" + "\n" + Record(_now.AddHours(-1), "a", 1000, 800, 50));
        var codex = new Codex(_folder);
        var usage = codex.Read(_now)!;
        Assert.Equal(("gpt-6-luna", "high", "25% of 200K", "40% of this week's limit", "60% of this week's limit", "Pro"),
            (usage.Model, usage.Effort, Words.Context(usage), Words.Of(usage.Limits), Words.Left(usage.Limits), usage.Plan));
        Assert.Equal((new Count(600, 80, 21, 800), 3, 1), (usage.Today.Count, usage.Today.Answers, usage.Conversations));
        Assert.Null(usage.Today.Cost);
        Assert.Equal(default, codex.Read(_now.AddDays(1))!.Today.Count);
    }

    /// <summary>However the files are read: a copy counts where it comes from, what has no record counts too, and limits alone are no use of it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Codex_counts_the_same_in_any_order(bool isParentLast)
    {
        static string Begin(string id) => $$$"""{"type":"session_meta","payload":{"id":"{{{id}}}","source":"cli"}}""" + "\n";
        static string Record(DateTimeOffset time, string id, string thread, int input) =>
            $$$$"""{"type":"token_usage_record","timestamp":"{{{{Text(time)}}}}","payload":{"thread_id":"{{{{thread}}}}","response_id":"{{{{id}}}}","usage":{"input_tokens":{{{{input}}}}}}}""" + "\n";
        var old = Record(_now.AddHours(-3), "a", "one", 100);
        Write("sessions/1.jsonl", Begin("one") + Model("gpt-6-luna") + old + Codex(_now.AddHours(-3), 100, 100) + Codex(_now.AddHours(-2), 300, 200), isParentLast ? _now : _now.AddHours(-2));
        Write("sessions/2.jsonl", Begin("two") + Model("gpt-6-sol") + old + Record(_now.AddHours(-1), "b", "two", 50) + Codex(_now.AddHours(-1), 350, 50, Primary(7, 10080, _now.AddDays(3))[..^1] + ",\"limit_id\":\"sol\"}"), _now.AddHours(-1));
        var codex = new Codex(_folder);
        var usage = codex.Read(_now)!;
        Assert.Equal((350, 3, 2, "gpt-6-sol", 50), (usage.Today.Count.Tokens, usage.Today.Answers, usage.Conversations, usage.Model, usage.Conversation.Tokens));
        Assert.Empty(usage.Limits);

        // Only limits, later on.
        Write("sessions/2.jsonl", $$$"""{"type":"event_msg","timestamp":"{{{Text(_now)}}}","payload":{"type":"token_count","info":null,"rate_limits":{{{Primary(8, 10080, _now.AddDays(3))}}}}}""" + " \n");
        usage = codex.Read(_now)!;
        Assert.Equal((_now.AddHours(-1), "gpt-6-sol", "8% of this week's limit"), (usage.UsedAt, usage.Model, Words.Of(usage.Limits)));
    }

    private static string Begin(string id, string source = "\"cli\"") => $$$"""{"type":"session_meta","payload":{"id":"{{{id}}}","source":{{{source}}}}}""" + "\n";

    private static string Record(DateTimeOffset time, string id, int input, string thread = "", int again = 0) =>
        $$$$"""{"type":"token_usage_record","timestamp":"{{{{Text(time)}}}}","payload":{"thread_id":"{{{{thread}}}}","response_id":"{{{{id}}}}","model":"gpt-6-luna","usage":{"input_tokens":{{{{input}}}},"cached_input_tokens":{{{{again}}}}}}}""" + "\n";

    private const string Helper = """{"subagent":{"other":"review"}}""";

    /// <summary>One that goes on from another begins with a copy of what that one had, whether there are records in it or only totals.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void Copied_totals_of_Codex_count_once(bool isParentLast, bool isHelper)
    {
        var first = Codex(_now.AddHours(-3), 100, 100);
        Write("sessions/1.jsonl", Begin("one") + first, isParentLast ? _now : _now.AddHours(-2));
        Write("sessions/2.jsonl", Begin("two", isHelper ? Helper : "\"cli\"") + Begin("one") + first + Codex(_now.AddHours(-1), 150, 50), _now.AddHours(-1));

        // This one wrote the copy down with a time of its own.
        Write("sessions/3.jsonl", Begin("three", isHelper ? Helper : "\"cli\"") + Begin("one") + Codex(_now.AddHours(-1), 100, 100) + Codex(_now.AddHours(-1), 107, 7), _now.AddHours(-1));
        var usage = new Codex(_folder).Read(_now)!;
        Assert.Equal((157, 3), (usage.Today.Count.Tokens, usage.Today.Answers));
        Assert.Equal(isHelper ? (100, 57, 1) : (157, 0, 3), (usage.Own.Count.Tokens, usage.Helpers.Count.Tokens, usage.Conversations));
    }

    /// <summary>A record without a conversation belongs to the one that began first, and what only the totals have isn't lost behind a copy.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Copied_records_of_Codex_count_where_they_come_from(bool isParentLast)
    {
        var a = Record(_now.AddHours(-3), "a", 100);
        Write("sessions/1.jsonl", Begin("one") + a, isParentLast ? _now : _now.AddHours(-2));
        Write("sessions/2.jsonl", Begin("two") + Begin("one") + a + Codex(_now.AddHours(-1), 150, 50), _now.AddHours(-1));
        var usage = new Codex(_folder).Read(_now)!;
        Assert.Equal((150, 2, 2, 50), (usage.Today.Count.Tokens, usage.Today.Answers, usage.Conversations, usage.Conversation.Tokens));
    }

    [Fact]
    public void A_record_of_Codex_is_enough_to_know_that_it_was_used()
    {
        Write("sessions/1.jsonl", Begin("one") + Model("gpt-6-sol") + Record(_now, "a", 100));
        var codex = new Codex(_folder);
        var usage = codex.Read(_now)!;
        Assert.Equal((_now, "gpt-6-sol", 100, "", 1), (usage.UsedAt, usage.Model, usage.Today.Count.Tokens, Words.Context(usage), usage.Conversations));

        // Its totals come later, and only limits after that.
        Write("sessions/1.jsonl", Codex(_now, 100, 100));
        Assert.Equal(100, codex.Read(_now)!.Today.Count.Tokens);
        Write("sessions/1.jsonl", $$$"""{"type":"event_msg","timestamp":"{{{Text(_now.AddHours(1))}}}","payload":{"type":"token_count","info":null,"rate_limits":{{{Primary(8, 10080, _now.AddDays(3))}}}}}""" + "\n");
        Assert.Equal(_now, codex.Read(_now.AddHours(1))!.UsedAt);
    }

    [Fact]
    public void What_was_only_read_again_counts_too()
    {
        static string Again(string line, int again) => line.Replace("\"cached_input_tokens\":0", $"\"cached_input_tokens\":{again}", StringComparison.Ordinal);
        Write("sessions/1.jsonl", Begin("one") + Record(_now.AddHours(-1), "a", 100) + Codex(_now.AddHours(-1), 100, 100) + Again(Codex(_now, 180, 80), 80));
        var usage = new Codex(_folder).Read(_now)!;
        Assert.Equal((new Count(100, 0, 0, 80), 2), (usage.Today.Count, usage.Today.Answers));
        Assert.Equal(80, usage.Conversation.Repeated);
    }

    /// <summary>A read that takes until after midnight already sees what is of the next day.</summary>
    [Fact]
    public void The_first_answer_of_a_day_is_never_lost()
    {
        var (late, early) = (new DateTimeOffset(DateTime.Today.AddDays(1).AddSeconds(-1)), new DateTimeOffset(DateTime.Today.AddDays(1).AddSeconds(5)));
        Write("sessions/1.jsonl", Begin("one") + Codex(late, 100, 100) + Codex(early, 130, 30) + Record(early, "a", 7), early);
        Write("projects/a/1.jsonl", Claude(late, "one", 100) + Claude(early, "two", 30), early);
        var codex = new Codex(_folder);
        var claude = new ClaudeCode(_folder, Plan());
        Assert.Equal((100, 200), (codex.Read(late)!.Today.Count.Tokens, claude.Read(late)!.Today.Count.Tokens));
        Assert.Equal((30, 130), (codex.Read(early)!.Today.Count.Tokens, claude.Read(early)!.Today.Count.Tokens));
    }

    /// <summary>What another file still has of it stays, and it is the same as if all were read anew.</summary>
    [Fact]
    public void A_file_that_gets_shorter_takes_only_its_own_along()
    {
        var a = Record(_now.AddHours(-3), "a", 100, "one") + $$$"""{"type":"response_item","timestamp":"{{{Text(_now)}}}","payload":{"type":"function_call","call_id":"c"}}""" + "\n";
        var file = Write("sessions/1.jsonl", Begin("one") + a + Record(_now.AddHours(-2), "b", 30, "one"));
        Write("sessions/2.jsonl", Begin("two") + Begin("one") + a);
        var codex = new Codex(_folder);
        Assert.Equal((130, 1), (codex.Read(_now)!.Today.Count.Tokens, codex.Read(_now)!.Tools));
        File.Delete(file);
        Write("sessions/1.jsonl", Begin("one"));
        foreach (var one in new[] { codex, new Codex(_folder) })
        {
            var usage = one.Read(_now)!;
            Assert.Equal((100, 1, 1), (usage.Today.Count.Tokens, usage.Today.Answers, usage.Tools));
        }
    }

    /// <summary>The newest file can be of a helper, and then an older one tells which model the user talks with.</summary>
    [Fact]
    public void Helpers_are_counted_and_not_taken_for_the_model_of_the_user()
    {
        const string Session = "\"sessionId\":\"s1\",";
        string From(string line, string more) => line.Replace("{\"type\":\"assistant\",", "{\"type\":\"assistant\"," + Session + more, StringComparison.Ordinal);
        var yesterday = _now.AddDays(-1);
        Write("projects/a/1.jsonl", From(Claude(yesterday, "one", 10, input: 400_000), "\"effort\":\"high\","), yesterday);
        Write("projects/a/2.jsonl", From(Claude(_now, "two", 10, "claude-haiku-5-5"), "\"effort\":\"low\",\"isSidechain\":true,"));
        var claude = new ClaudeCode(_folder, Plan());
        var usage = claude.Read(_now)!;
        Assert.Equal(("Opus 5.6", "high", "40% of 1M", 1, 110), (usage.Model, usage.Effort, Words.Context(usage), usage.Today.Answers, usage.Today.Count.Tokens));

        // Shortened, and with what the status line knows of it.
        Write("projects/a/2.jsonl", $$$$$$$$"""{"type":"system","subtype":"compact_boundary",{{{{{{{{Session}}}}}}}}"timestamp":"{{{{{{{{Text(_now)}}}}}}}}","compactMetadata":{"preTokens":405000,"postTokens":100000}}""" + "\n");
        File.WriteAllText(Status, $$$$$"""{"session_id":"s1","context_window":{"context_window_size":200000},"rate_limits":{"five_hour":{"used_percentage":12.4,"resets_at":{{{{{_now.AddHours(2).ToUnixTimeSeconds()}}}}}}}}""");
        File.SetLastWriteTimeUtc(Status, _now.UtcDateTime);
        usage = claude.Read(_now)!;
        Assert.Equal(("50% of 200K", "12% of the 5-hour limit"), (Words.Context(usage), Words.Of(usage.Limits)));
    }

    [Fact]
    public void What_it_would_cost_is_told_when_all_prices_are_known()
    {
        const string Price = "\"inputTokens\":4,\"outputTokens\":20,\"promptCacheWriteTokens\":5,\"promptCacheWrite1hTokens\":8,\"promptCacheReadTokens\":0.2,\"webSearchRequests\":0.01";
        File.WriteAllText(Settings, "{\"oauthAccount\":{\"organizationType\":\"claude_max\",\"organizationRateLimitTier\":\"default_claude_max_20x\"},\"additionalModelCostsCache\":{\"claude-opus-5-6\":{" + Price
            + ",\"longPrompt\":{\"abovePromptTokens\":2000000," + Price.Replace(":4,", ":40,", StringComparison.Ordinal) + "}}}}");
        Write("projects/a/1.jsonl", $$$$$$$$"""{"type":"assistant","timestamp":"{{{{{{{{Text(_now)}}}}}}}}","message":{"id":"one","model":"claude-opus-5-6","usage":{"input_tokens":1000000,"cache_creation_input_tokens":200000,"cache_creation":{"ephemeral_1h_input_tokens":100000},"cache_read_input_tokens":500000,"output_tokens":100000,"server_tool_use":{"web_search_requests":2}}}}""" + "\n");
        var claude = new ClaudeCode(_folder, Plan());
        var usage = claude.Read(_now)!;
        Assert.Equal(("$7.42", "Max 20x"), (Words.Cost(usage.Today.Cost), usage.Plan));

        // A long one costs more, and one of an unknown model makes the sum unknown.
        Write("projects/a/1.jsonl", Claude(_now, "two", 0, input: 3_000_000, repeated: 0));
        Assert.Equal("$127", Words.Cost(claude.Read(_now)!.Today.Cost));
        Write("projects/a/1.jsonl", Claude(_now, "three", 1, "claude-new-9"));
        Assert.Null(claude.Read(_now)!.Today.Cost);
    }

    [Fact]
    public void Tools_searches_and_the_time_worked_are_counted_once()
    {
        string Answer(int minute, string id, string content) => $$$$$$"""{"type":"assistant","version":"3.1","sessionId":"s1","timestamp":"{{{{{{Text(_now.AddMinutes(minute))}}}}}}","message":{"id":"{{{{{{id}}}}}}","model":"claude-opus-5-6","content":[{{{{{{content}}}}}}],"usage":{"input_tokens":1,"output_tokens":1,"server_tool_use":{"web_search_requests":1}}}}""" + "\n";
        const string Tool = """{"type":"tool_use","id":"t1"}""";
        Write("projects/a/1.jsonl", Answer(-60, "a", Tool) + Answer(-60, "a", """{"type":"text"},{"type":"tool_use","id":"t2"}""") + Answer(-57, "b", "") + Answer(-20, "c", "") + Answer(-18, "d", "")
            + $$$"""{"type":"system","subtype":"compact_boundary","uuid":"u1","sessionId":"s1","timestamp":"{{{Text(_now)}}}","compactMetadata":{"postTokens":5}}""" + "\n");
        Write("projects/a/2.jsonl", Answer(-60, "a", Tool));
        var usage = new ClaudeCode(_folder, Plan()).Read(_now)!;
        Assert.Equal((2, 4, 1, "5 minutes", "3.1", "4 answers"), (usage.Tools, usage.Searches, usage.Shortened, Words.Time(usage.Worked), usage.Version, Words.Count(usage.Today.Answers, "answer")));
        Assert.Equal(["2 hours 1 minute", "1 hour", "", "25 hours"], new[] { 121, 60, 0, 1500 }.Select(m => Words.Time(TimeSpan.FromMinutes(m))));

        Write("sessions/1.jsonl", Model("gpt-6-luna") + string.Concat(new[] { "function_call", "custom_tool_call", "web_search_call", "function_call" }.Select((kind, at) =>
            $$$$"""{"type":"response_item","timestamp":"{{{{Text(_now)}}}}","payload":{"type":"{{{{kind}}}}","call_id":"c{{{{at % 3}}}}"}}""" + "\n"))
            + $$$"""{"timestamp":"{{{Text(_now)}}}","type":"compacted","payload":{}}""" + "\n" + Codex(_now, 100, 100));
        usage = new Codex(_folder).Read(_now)!;
        Assert.Equal((2, 1, 1), (usage.Tools, usage.Searches, usage.Shortened));
    }

    [Theory]
    [InlineData("claude-opus-5-6", 1_000_000)]
    [InlineData("claude-fable-5", 1_000_000)]
    [InlineData("claude-opus-4-6", 1_000_000)]
    [InlineData("claude-haiku-4-5-20251001", 200_000)]
    [InlineData("claude-sonnet-4-20250514", 200_000)]
    [InlineData("something-else", 0)]
    public void The_size_of_a_context_is_known_by_the_model(string model, long size) => Assert.Equal(size, ClaudeCode.WindowOf(model));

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
    public void A_full_limit_is_told_of_once_until_it_starts_again()
    {
        var warned = new Dictionary<(string, string), DateTimeOffset?>();
        bool Told(double percent, DateTimeOffset? resets) => AiUsagePlugin.IsNews(warned, "codex", new("limit", percent, resets), 80);
        Assert.False(Told(79, _now));
        Assert.Equal([true, false, false, false], new[] { 0, 2, -3, 60 }.Select(s => Told(81, _now.AddSeconds(s))));
        Assert.False(Told(79, _now));
        Assert.False(Told(82, null));
        Assert.False(Told(10, _now.AddHours(5)));
        Assert.True(Told(80, _now.AddHours(5).AddSeconds(1)));
        warned.Clear();
        Assert.Equal([true, false, false, true], new[] { 80, 90, 5, 85 }.Select(p => Told(p, null)));
    }

    /// <summary>A line of Claude Code with what matters for whether it works.</summary>
    private static string Line(DateTimeOffset time, string type, string message, string more = "") =>
        $$$"""{"type":"{{{type}}}","timestamp":"{{{Text(time)}}}"{{{more}}},"message":{{{message}}}}""" + "\n";

    private static string User(DateTimeOffset time, string text, string more = "") => Line(time, "user", $$"""{"content":"{{text}}"}""", more);

    private static string Result(DateTimeOffset time, string id) => Line(time, "user", $$"""{"content":[{"type":"tool_result","tool_use_id":"{{id}}","content":"[Request interrupted"}]}""");

    private static string Said(DateTimeOffset time, string stop, string tool = "", string id = "", string more = "", string model = "claude-opus-5-6") => Line(time, "assistant",
        $$$"""{"id":"{{{Guid.NewGuid()}}}","model":"{{{model}}}","stop_reason":"{{{stop}}}","usage":{"output_tokens":1},"content":[{"type":"{{{(tool.Length > 0 ? "tool_use" : "text")}}}","name":"{{{tool}}}","id":"{{{id}}}"}]}""", more);

    [Fact]
    public void Claude_Code_is_followed_until_it_is_done()
    {
        var claude = new ClaudeCode(_folder, Plan());
        var at = _now.AddMinutes(-20);
        (Doing Doing, double Seconds)? After(string lines)
        {
            Write("projects/a/1.jsonl", lines);
            claude.Read(_now);
            return claude.Works is [var work] ? (work.Doing, work.Took.TotalSeconds) : null;
        }

        // What the app does itself is no work.
        Assert.Null(After(User(at, "<command-name>/usage</command-name>") + User(at, "<local-command-stdout></local-command-stdout>") + User(at, "Caveat", ",\"isMeta\":true")));
        Assert.Equal((Doing.Working, 0), After(User(at, "Hello")));
        Assert.Equal((Doing.Working, 10), After(Said(at.AddSeconds(10), "tool_use", "Bash", "a")));
        Assert.Equal((Doing.Working, 20), After(Result(at.AddSeconds(20), "a")));

        // What is written meanwhile belongs to the same work, and helpers don't end it.
        Assert.Equal((Doing.Working, 30), After(User(at.AddSeconds(30), "And this")));
        Assert.Equal((Doing.Working, 30), After(Said(at.AddSeconds(35), "end_turn", more: ",\"isSidechain\":true") + Said(at.AddSeconds(36), "stop_sequence", model: "<synthetic>")));

        // A question waits for its own answer, and not for that of another tool.
        Assert.Equal((Doing.Asking, 40), After(Said(at.AddSeconds(40), "tool_use", "AskUserQuestion", "q") + Said(at.AddSeconds(41), "tool_use", "Read", "r") + Result(at.AddSeconds(42), "r")));
        Assert.Equal((Doing.Working, 50), After(Result(at.AddSeconds(50), "q")));
        Assert.Equal((Doing.Done, 60), After(Said(at.AddSeconds(60), "end_turn") + Said(at.AddSeconds(61), "end_turn")));
        Assert.Equal((Doing.Done, 60), After(User(at.AddSeconds(70), "<command-name>/clear</command-name>") + User(at.AddSeconds(71), "Summary", ",\"isCompactSummary\":true")));

        // A command of the user's own is work once it is answered.
        Assert.Equal((Doing.Done, 5), After(Said(at.AddSeconds(75), "end_turn")));
        Assert.Equal((Doing.Nothing, 5), After(User(at.AddSeconds(80), "Go") + User(at.AddSeconds(85), "[Request interrupted by user]")));
        Assert.Equal((Doing.Failed, 5), After(User(at.AddSeconds(90), "Go") + Said(at.AddSeconds(95), "stop_sequence", more: ",\"isApiErrorMessage\":true", model: "<synthetic>")));
        Assert.Equal((Doing.Asking, 1), After(User(at.AddSeconds(100), "Go") + Said(at.AddSeconds(101), "tool_use", "ExitPlanMode", "p")));

        // One that was closed in the middle doesn't make the next work longer, and other programs aren't told of.
        Assert.Equal((Doing.Working, 0), After(User(at.AddHours(2), "Later")));
        Write("projects/a/2.jsonl", User(at, "Hello", ",\"entrypoint\":\"sdk-cli\""));
        Assert.Equal((Doing.Working, 0), After(""));
    }

    [Fact]
    public void Codex_is_followed_until_it_is_done()
    {
        var codex = new Codex(_folder);
        var at = _now.AddMinutes(-20);
        string Event(int seconds, string type) => $$$"""{"type":"event_msg","timestamp":"{{{Text(at.AddSeconds(seconds))}}}","payload":{"type":"{{{type}}}"}}""" + "\n";
        string Item(int seconds, string type, string name, string id) => $$$"""{"type":"response_item","timestamp":"{{{Text(at.AddSeconds(seconds))}}}","payload":{"type":"{{{type}}}","name":"{{{name}}}","call_id":"{{{id}}}"}}""" + "\n";
        (Doing Doing, double Seconds) After(string lines)
        {
            Write("sessions/1.jsonl", lines);
            codex.Read(_now);
            var work = Assert.Single(codex.Works);
            return (work.Doing, work.Took.TotalSeconds);
        }

        Write("sessions/2.jsonl", Begin("helper", """{"subagent":{"other":"review"}}""") + Event(0, "task_started"));
        Assert.Equal((Doing.Working, 0), After(Begin("one") + Event(0, "task_started")));
        Assert.Equal((Doing.Asking, 5), After(Item(5, "function_call", "request_user_input", "q") + Item(6, "function_call_output", "", "other")));
        Assert.Equal((Doing.Working, 9), After(Item(9, "function_call_output", "", "q")));
        Assert.Equal((Doing.Done, 12), After(Event(12, "task_complete")));
        Assert.Equal((Doing.Nothing, 3), After(Event(20, "task_started") + Event(23, "turn_aborted")));
    }

    [Fact]
    public void Lengths_of_time_are_in_words() => Assert.Equal(["a moment", "1 minute", "59 minutes", "1 hour", "23 hours", "5 days"],
        new[] { 0.5, 1, 59.9, 60, 1439, 7300 }.Select(m => Words.Of(TimeSpan.FromMinutes(m))));

    /// <summary>All of it against a server that is part of the test.</summary>
    [Fact]
    public void It_is_told_when_asked_and_announced_only_where_wanted_and_while_working() => OneThread.Run(async () =>
    {
        string[] folders = ["CLAUDE_CONFIG_DIR", "CODEX_HOME", "AIUSAGE_HOME"];
        var before = folders.Select(Environment.GetEnvironmentVariable).ToList();
        Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", Path.Combine(_folder, "claude"));
        Environment.SetEnvironmentVariable("CODEX_HOME", Path.Combine(_folder, "codex"));
        Environment.SetEnvironmentVariable("AIUSAGE_HOME", _folder);
        HashSet<string> open = ["codex", "claude"];
        try
        {
            var clock = new FakeTimeProvider(_now);
            using var server = new ScriptedServer();
            await using var t = new TestApp(server.Config("#a", "#b"), clock: clock, folder: Path.Combine(_folder, "data")) { Server = server };
            if (!OperatingSystem.IsWindows())
            {
                // There it can't be had at all.
                var refused = Assert.ThrowsAny<Exception>(() => PluginTests.Install(t, typeof(AiUsagePlugin), _folder));
                Assert.Contains("AiUsage works only on Windows", refused.Message, StringComparison.Ordinal);
                return;
            }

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
            Assert.Equal("! The AI app that is open wasn't used in the last 7 days", t.Listener.Said[^1]);
            Assert.False(await Type("/aiusage list"));

            Write("claude/projects/a/1.jsonl", Claude(_now.AddHours(-1), "one", 1100));
            Write("codex/sessions/1.jsonl", Model("gpt-6-luna") + Codex(_now, 2500, 2500, Primary(40, 10080, _now.AddDays(3).AddMinutes(1))));
            Assert.True(await Type("/aiusage -me"));
            Assert.Equal("! me is using Codex with gpt-6-luna, 40% of this week's limit, 2.5K tokens today", t.Listener.Said[^1]);
            Assert.True(await Type("/aiusage claude -me"));
            Assert.StartsWith("! me is using Claude Code with Opus 5.6", t.Listener.Said[^1], StringComparison.Ordinal);
            Assert.EndsWith("1.2K tokens today", t.Listener.Said[^1], StringComparison.Ordinal);
            Assert.Equal("Codex, 3 days", Variables.Fill("$aiusage.agent, $aiusage.reset", t.Network));
            Assert.True(await Type("/set AiUsage.tool claude"));
            Assert.Equal("Claude Code", Variables.Fill("$aiusage.agent", t.Network));
            Assert.True(await Type("/set AiUsage.tool auto"));
            Assert.True(await Type("/aiusage list"));
            Assert.Equal("! 2 AI apps listed", t.Listener.Said[^1]);
            Assert.Contains(channel.Lines, l => l.Text == "Codex: gpt-6-luna, 40% of this week's limit, starts again in 3 days, 2.5K tokens in 1 answer today, used just now");
            Assert.False(await Type("/aiusage nothing"));
            Assert.Equal("! There is no part nothing. /aiusage parts has them all", t.Listener.Said[^1]);

            // Only some of it, of one tool, and as the settings say.
            Assert.True(await Type("/aiusage answers, tokens -me"));
            Assert.Equal("! Codex. Answers today: 1 answer, Tokens today: 2.5K", t.Listener.Said[^1]);
            Assert.True(await Type("/set AiUsage.numbers full"));
            Assert.True(await Type("/set AiUsage.count_repeated on"));
            Assert.True(await Type("/aiusage claude answers tokens -me"));
            Assert.Equal("! Claude Code. Answers today: 1 answer, Tokens today: 6,200", t.Listener.Said[^1]);
            Assert.False(await Type("/aiusage codex cost"));
            Assert.Equal("! Codex doesn't tell that", t.Listener.Said[^1]);
            Assert.False(await Type("/aiusage claude usage"));
            Assert.StartsWith("! Claude Code hasn't written down your limits lately. ", t.Listener.Said[^1], StringComparison.Ordinal);
            Assert.True(await Type("/aiusage parts"));
            Assert.Contains(channel.Lines, l => l.Text == "left, Limits left: 60% of this week's limit");
            foreach (var (part, isRepeated) in new[] { ("tokens", "on"), ("chattokens", "on"), ("tokens", "off"), ("chattokens", "off") })
            {
                Assert.True(await Type("/set AiUsage.count_repeated " + isRepeated));
                Assert.True(await Type($"/aiusage claude {part},-ME"));
                Assert.EndsWith(isRepeated == "on" ? ": 6,200" : ": 1,200", t.Listener.Said[^1], StringComparison.Ordinal);
            }

            Assert.True(await Type("/set AiUsage.numbers short"));
            Assert.Equal("Codex (2.5K tokens) and Claude Code (1.2K tokens)", Variables.Fill("$aiusage.all", t.Network));

            // The length of a limit tells which one it is, and not its name or when it starts again.
            var limits = $$$"""{"primary":{"used_percent":1,"window_minutes":7,"resets_at":{{{_now.AddMinutes(5).ToUnixTimeSeconds()}}}},"secondary":{"used_percent":40,"window_minutes":10080,"resets_at":{{{_now.AddDays(3).AddMinutes(1).ToUnixTimeSeconds()}}}}}""";
            Write("codex/sessions/1.jsonl", Codex(_now, 2500, 2500, limits));
            Assert.True(await Type("/aiusage hours week weekreset, -me"));
            Assert.Equal("! Codex. Hourly limit: 1%, Weekly limit: 40%, Weekly limit starts again in: 3 days", t.Listener.Said[^1]);
            Write("codex/sessions/1.jsonl", Codex(_now, 2500, 2500, Primary(40, 10080, _now.AddDays(3).AddMinutes(1))));

            // Every preset only has variables that there are.
            var names = it.Variables.Select(v => v.Name).ToHashSet();
            Assert.All(it.OwnSettings.Single(s => s.Name == "format").Presets, one => Assert.All(
                System.Text.RegularExpressions.Regex.Matches(one.Value, @"\$([a-z]+)"), m => Assert.Contains(m.Groups[1].Value, names)));

            // Without one that is open, only the user is told so.
            open.Clear();
            Assert.False(await Type("/aiusage"));
            Assert.Equal("! Neither Codex nor Claude Code is open", t.Listener.Said[^1]);
            Assert.Equal("", Variables.Fill("$aiusage.all$aiusage.tokens", t.Network));
            Assert.True(await Type("/aiusage list"));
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
            await t.Until(() => Variables.Fill("$aiusage.model", t.Network) == "gpt-6-sol", "the new model");
            Write("codex/sessions/1.jsonl", Codex(clock.GetUtcNow(), 2510, 10, Primary(40, 10080, _now.AddDays(3).AddMinutes(1))));
            Assert.True(await Type("/aiusage -me"));
            const string Told = "PRIVMSG #a :\u0001ACTION is using Codex with gpt-6-luna, 40% of this week's limit, 2.5K tokens today\u0001";
            Assert.True(await Type("/aiusage"));
            Assert.Equal(Told, await server.Expect("PRIVMSG"));

            // The user is told once when a limit gets full, and nobody else is.
            Assert.True(await Type("/set AiUsage.warn_at 40"));
            await Pass(TimeSpan.FromMinutes(6));
            Assert.Single(channel.Lines, l => l.Text == "Codex: you have used 40% of this week's limit. It starts again in 2 days");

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

            // Only the user is told when one is done, and only once they want that.
            int Heard(string text) => channel.Lines.Count(l => l.Text == text);
            const string Asks = "Claude Code needs your answer";
            const string IsDone = "Claude Code is done, after 45 seconds";
            Assert.False(await Type("/aiusage done"));
            var began = clock.GetUtcNow();
            Write("claude/projects/a/1.jsonl", User(began.AddSeconds(-45), "Hello") + Said(began, "end_turn"));
            await Pass(TimeSpan.FromMinutes(1));
            Assert.Equal(0, Heard(IsDone));
            Assert.True(await Type("/aiusage done"));
            Assert.Equal("! Claude Code was done 1 minute ago, after 45 seconds", t.Listener.Said[^1]);
            Assert.True(await Type("/aiusage done on"));
            Assert.Equal("! You are told when an AI app needs your answer, or is done after 30 seconds or more", t.Listener.Said[^1]);
            Assert.False(await Type("/aiusage done maybe"));
            await Pass(TimeSpan.FromMinutes(1));
            Assert.Equal(0, Heard(IsDone));

            // A question at once, what took long enough once, also when another conversation has a copy of it, and what was quick not at all.
            began = clock.GetUtcNow();
            Write("claude/projects/a/1.jsonl", User(began, "Go") + Said(began.AddSeconds(1), "tool_use", "AskUserQuestion", "q"));
            await Pass(TimeSpan.FromMinutes(1));
            await t.Until(() => Heard(Asks) == 1, "the question");
            Assert.Contains(Asks, t.Listener.Said[^1], StringComparison.Ordinal);
            began = clock.GetUtcNow();
            var done = User(began.AddSeconds(-45), "Go") + Said(began, "end_turn");
            Write("claude/projects/a/1.jsonl", Result(began.AddSeconds(-50), "q") + Said(began.AddSeconds(-49), "end_turn") + done);
            Write("claude/projects/a/3.jsonl", done);
            await Pass(TimeSpan.FromMinutes(1));
            await t.Until(() => Heard(IsDone) == 1, "the end");
            began = clock.GetUtcNow();
            Write("claude/projects/a/3.jsonl", User(began, "Work"));
            Write("claude/projects/a/1.jsonl", User(began.AddSeconds(-5), "Quick") + Said(began, "end_turn"));
            await Pass(TimeSpan.FromMinutes(3));
            Assert.DoesNotContain(channel.Lines, l => l.Text.StartsWith("Claude Code is done, after 5 ", StringComparison.Ordinal));
            Assert.True(await Type("/set AiUsage.done_after 0"));
            began = clock.GetUtcNow();
            Write("claude/projects/a/1.jsonl", User(began.AddSeconds(-5), "Quick") + Said(began, "end_turn"));
            await Pass(TimeSpan.FromMinutes(1));
            await t.Until(() => Heard("Claude Code is done, after 5 seconds. It still works in 1 other conversation") == 1, "the quick one");
            Assert.True(await Type("/aiusage done off"));
            began = clock.GetUtcNow();
            Write("claude/projects/a/1.jsonl", User(began.AddSeconds(-45), "Go") + Said(began, "end_turn"));
            await Pass(TimeSpan.FromMinutes(1));
            Assert.Equal((1, 1, 3), (Heard(Asks), Heard(IsDone), Sent()));
        }
        finally
        {
            // Never back to the folders of the user of this computer, since other tests load it too.
            for (var i = 0; i < folders.Length; i++)
            {
                Environment.SetEnvironmentVariable(folders[i], before[i]);
            }
        }
    });
}
