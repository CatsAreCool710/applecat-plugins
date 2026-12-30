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
    public void The_context_counts_tokens_until_the_size_is_known()
    {
        var reader = new ClaudeCode(_folder, Plan());
        Write("projects/1.jsonl", Claude(_now.AddHours(-1), "1", 100, "claude-opus-4-6", 175_000));
        Assert.Equal("180K tokens", Words.Context(reader.Read(_now)!));
        Write("projects/1.jsonl", Claude(_now, "2", 100, "claude-opus-4-6", 205_000));
        Assert.Equal("21% of 1M", Words.Context(reader.Read(_now)!));
    }

    [Fact]
    public void Only_the_conversation_that_filled_the_larger_context_keeps_it_after_shortening()
    {
        var reader = new ClaudeCode(_folder, Plan());
        var first = Claude(_now.AddMinutes(-2), "a", 1, "claude-opus-4-6", 220_000).Insert(1, "\"sessionId\":\"one\",");
        var shorter = $$$"""{"type":"system","subtype":"compact_boundary","sessionId":"one","timestamp":"{{{Text(_now.AddMinutes(-1))}}}","compactMetadata":{"postTokens":50000}}""" + "\n";
        Write("projects/a.jsonl", first + shorter);
        Assert.Equal("5% of 1M", Words.Context(reader.Read(_now)!));
        Write("projects/b.jsonl", Claude(_now, "b", 1, "claude-opus-4-6", 45_000).Insert(1, "\"sessionId\":\"two\","));
        Assert.Equal("50K tokens", Words.Context(reader.Read(_now)!));
    }

    [Fact]
    public void The_large_context_can_be_turned_off()
    {
        Assert.Equal(200_000, ClaudeCode.WindowOf("claude-opus-4-6[1m]", disabled: true));
        Assert.Equal(200_000, ClaudeCode.WindowOf("claude-opus-5", disabled: true));
    }

    [Fact]
    public void A_day_begins_at_the_first_local_time_it_has()
    {
        var add = TimeZoneInfo.TransitionTime.CreateFixedDateRule(DateTime.MinValue, 3, 1);
        var take = TimeZoneInfo.TransitionTime.CreateFixedDateRule(DateTime.MinValue.AddHours(1), 10, 1);
        var change = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(new DateTime(2025, 1, 1), new DateTime(2027, 12, 31), TimeSpan.FromHours(1), add, take);
        var zone = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(2), "test", "early", "late", [change]);
        var skipped = new DateTimeOffset(2026, 3, 1, 1, 0, 0, TimeSpan.FromHours(3));
        var twice = new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.FromHours(3));
        Assert.True(skipped.EqualsExact(Day.Start(skipped.AddHours(5), zone)));
        Assert.True(twice.EqualsExact(Day.Start(twice.AddHours(5), zone)));
    }

    [Fact]
    public void A_wait_of_nearly_two_days_is_given_in_hours() => Assert.Equal("47 hours", Words.Of(TimeSpan.FromHours(47)));

    [Fact]
    public void A_higher_warning_comes_when_the_limit_is_reached_again()
    {
        var warned = new Dictionary<(string, string), (DateTimeOffset? Resets, double Percent)>();
        bool Told(int percent, int threshold) => AiUsagePlugin.IsNews(warned, "claude", new("week", percent, _now), threshold);
        Assert.True(Told(52, 50));
        Assert.False(Told(71, 80));
        Assert.True(Told(81, 80));
        Assert.False(Told(82, 80));
        Assert.False(Told(82, 50));
    }

    [Fact]
    public void Reading_an_older_file_last_keeps_the_latest_version()
    {
        var reader = new ClaudeCode(_folder, Plan());
        Write("projects/1.jsonl", Claude(_now, "a", 1).Insert(1, "\"version\":\"3.2\","));
        Assert.Equal("3.2", reader.Read(_now)!.Version);
        Write("projects/2.jsonl", Claude(_now.AddHours(-1), "b", 1).Insert(1, "\"version\":\"3.1\","));
        Assert.Equal("3.2", reader.Read(_now)!.Version);
    }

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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_counter_and_a_different_record_both_count(bool recordFirst)
    {
        var answer = Record(_now, "a", 100, "one");
        var counter = Codex(_now, 150, 50);
        Write("sessions/1.jsonl", Begin("one") + (recordFirst ? answer + counter : counter + answer));
        var usage = new Codex(_folder).Read(_now)!;
        Assert.Equal((150, 2), (usage.Today.Count.Tokens, usage.Today.Answers));
    }

    [Fact]
    public void A_repeated_total_after_midnight_adds_nothing()
    {
        var early = new DateTimeOffset(DateTime.Today.AddDays(1).AddSeconds(2));
        var late = early.AddSeconds(-4);
        var codex = new Codex(_folder);
        Write("sessions/1.jsonl", Begin("one") + Codex(late, 100, 100), late);
        Assert.Equal(100, codex.Read(late)!.Today.Count.Tokens);
        Write("sessions/1.jsonl", Codex(early, 100, 100), early);
        Assert.Equal(default, codex.Read(early)!.Today);
        Assert.Equal(default, new Codex(_folder).Read(early)!.Today);
    }

    [Theory]
    [InlineData(true, -10)]
    [InlineData(false, -10)]
    [InlineData(false, -2)]
    public void A_fork_leaves_earlier_answers_on_their_own_day(bool records, int days)
    {
        var old = _now.AddDays(days);
        string First(DateTimeOffset at) => (records ? Record(at, "a", 100, "one") : "") + Codex(at, 100, 100);
        Write("sessions/rollout-one.jsonl", Begin("one") + First(old), old);
        Write("sessions/rollout-two.jsonl", Begin("two") + Begin("one") + First(_now.AddMinutes(-5)) + Record(_now, "b", 30, "two") + Codex(_now, 130, 30));
        var codex = new Codex(_folder);
        for (var i = 0; i < 2; i++)
        {
            var usage = codex.Read(_now)!;
            Assert.Equal((30, 1, 1), (usage.Today.Count.Tokens, usage.Today.Answers, usage.Conversations));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_later_total_in_the_parent_does_not_hide_the_forks_answer(bool parentLast)
    {
        var first = Codex(_now.AddMinutes(-10), 100, 100);
        var fork = Begin("two").Replace("\"type\":", $"\"timestamp\":\"{Text(_now.AddMinutes(-5))}\",\"type\":", StringComparison.Ordinal);
        Write("sessions/one.jsonl", Begin("one") + first + Codex(_now, 150, 50), parentLast ? _now : _now.AddHours(-1));
        Write("sessions/two.jsonl", fork + Begin("one") + first + Codex(_now.AddMinutes(-1), 150, 50), _now.AddMinutes(-1));
        var usage = new Codex(_folder).Read(_now)!;
        Assert.Equal((200, 3, 2), (usage.Today.Count.Tokens, usage.Today.Answers, usage.Conversations));
    }

    [Fact]
    public void The_next_answer_can_be_the_same_size_as_the_copy()
    {
        var start = _now.AddMinutes(-1);
        var first = Record(start, "a", 100, "one") + Codex(start, 100, 100);
        Write("sessions/one.jsonl", Begin("one") + first);
        Write("sessions/two.jsonl", Begin("two") + Begin("one") + first + Codex(_now, 200, 100));
        var usage = new Codex(_folder).Read(_now)!;
        Assert.Equal((200, 2), (usage.Today.Count.Tokens, usage.Today.Answers));
    }

    [Fact]
    public void A_record_can_fall_between_two_totals()
    {
        Write("sessions/one.jsonl", Begin("one") + Codex(_now.AddMinutes(-3), 20, 20)
            + Record(_now.AddMinutes(-1), "a", 100, "one") + Codex(_now, 170, 50));
        var usage = new Codex(_folder).Read(_now)!;
        Assert.Equal((170, 3), (usage.Today.Count.Tokens, usage.Today.Answers));
    }

    [Fact]
    public void A_fork_can_have_an_older_parent_than_its_parent()
    {
        var early = _now.AddDays(-15);
        Write("sessions/rollout-one.jsonl", Begin("one") + Codex(early, 100, 100), early);
        Write("sessions/rollout-two.jsonl", Begin("two") + Begin("one") + Codex(early.AddDays(3), 120, 20), early.AddDays(3));
        Write("sessions/rollout-three.jsonl", Begin("three") + Begin("two") + Codex(_now, 100, 100) + Codex(_now, 120, 20) + Codex(_now, 130, 10));
        Assert.Equal(10, new Codex(_folder).Read(_now)!.Today.Count.Tokens);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_matched_record_does_not_hide_a_later_gap(bool recorded)
    {
        var before = _now.AddMinutes(-3);
        Write("sessions/one.jsonl", Begin("one") + (recorded ? Record(before, "a", 20, "one") : "")
            + Codex(before, 20, 20) + Codex(_now, 170, 50));
        var usage = new Codex(_folder).Read(_now)!;
        Assert.Equal(170, usage.Today.Count.Tokens);
    }

    /// <summary>One that goes on from another begins with a copy of what that one had, whether there are records in it or only totals. The names of the files say nothing of which was first.</summary>
    [Theory]
    [InlineData(true, false, "1")]
    [InlineData(false, false, "1")]
    [InlineData(true, true, "1")]
    [InlineData(false, true, "1")]
    [InlineData(true, false, "9")]
    [InlineData(false, false, "9")]
    [InlineData(true, true, "9")]
    [InlineData(false, true, "9")]
    public void Copied_totals_of_Codex_count_once(bool isParentLast, bool isHelper, string parent)
    {
        var first = Codex(_now.AddHours(-3), 100, 100);
        Write($"sessions/{parent}.jsonl", Begin("one") + first, isParentLast ? _now : _now.AddHours(-2));
        Write("sessions/2.jsonl", Begin("two", isHelper ? Helper : "\"cli\"") + Begin("one") + first + Codex(_now.AddHours(-1), 150, 50), _now.AddHours(-1));

        // This one wrote the copy down with a time of its own.
        Write("sessions/3.jsonl", Begin("three", isHelper ? Helper : "\"cli\"") + Begin("one") + Codex(_now.AddHours(-1), 100, 100) + Codex(_now.AddHours(-1), 107, 7), _now.AddHours(-1));
        var usage = new Codex(_folder).Read(_now)!;
        Assert.Equal((157, 3), (usage.Today.Count.Tokens, usage.Today.Answers));
        Assert.Equal(isHelper ? (100, 57, 1) : (157, 0, 3), (usage.Own.Count.Tokens, usage.Helpers.Count.Tokens, usage.Conversations));
    }

    /// <summary>A record without a conversation belongs to the one that others go on from, and what only the totals have isn't lost behind a copy.</summary>
    [Theory]
    [InlineData(true, "1")]
    [InlineData(false, "1")]
    [InlineData(true, "9")]
    [InlineData(false, "9")]
    public void Copied_records_of_Codex_count_where_they_come_from(bool isParentLast, string parent)
    {
        var a = Record(_now.AddHours(-3), "a", 100);
        Write($"sessions/{parent}.jsonl", Begin("one") + a, isParentLast ? _now : _now.AddHours(-2));
        Write("sessions/2.jsonl", Begin("two") + Begin("one") + a + Codex(_now.AddHours(-1), 150, 50), _now.AddHours(-1));
        var usage = new Codex(_folder).Read(_now)!;
        Assert.Equal((150, 2, 2, 50), (usage.Today.Count.Tokens, usage.Today.Answers, usage.Conversations, usage.Conversation.Tokens));
    }

    /// <summary>What was answered before is of the one that was gone on from, also when it is read after the other.</summary>
    [Theory]
    [InlineData("1", "2")]
    [InlineData("2", "1")]
    public void Conversations_of_Codex_are_counted_the_same_whatever_their_files_are_called(string parent, string child)
    {
        var a = Record(_now.AddHours(-3), "a", 100);
        Write($"sessions/{parent}.jsonl", Begin("one") + a);
        Write($"sessions/{child}.jsonl", Begin("two") + Begin("one") + a + Record(_now.AddHours(-2), "b", 30));
        var usage = new Codex(_folder).Read(_now)!;
        Assert.Equal((130, 2, 2, 30), (usage.Today.Count.Tokens, usage.Today.Answers, usage.Conversations, usage.Conversation.Tokens));
    }

    /// <summary>The same total at the same time says nothing by itself. A copy is of a conversation that the other goes on from, of the same one, or has an answer in common.</summary>
    [Fact]
    public void Conversations_of_Codex_that_have_nothing_to_do_with_each_other_both_count()
    {
        var first = Codex(_now, 100, 100);
        Write("sessions/1.jsonl", Begin("one") + first);
        Write("sessions/2.jsonl", Begin("two") + first);
        var usage = new Codex(_folder).Read(_now)!;
        Assert.Equal((200, 2, 2), (usage.Today.Count.Tokens, usage.Today.Answers, usage.Conversations));

        // Both go on from one whose file is gone.
        Write("sessions/3.jsonl", Begin("three") + Begin("lost") + Codex(_now, 40, 40));
        Write("sessions/4.jsonl", Begin("four") + Begin("lost") + Codex(_now, 40, 40));
        Assert.Equal(240, new Codex(_folder).Read(_now)!.Today.Count.Tokens);

        // Neither says where it is from.
        var both = Record(_now, "a", 7) + Codex(_now, 7, 7);
        Write("sessions/5.jsonl", both);
        Write("sessions/6.jsonl", both);
        Assert.Equal(247, new Codex(_folder).Read(_now)!.Today.Count.Tokens);
    }

    /// <summary>Versions of Codex before the records have only totals, and some answers have both.</summary>
    [Fact]
    public void Answers_that_only_the_totals_of_Codex_tell_of_have_a_model_and_a_time()
    {
        Write("sessions/1.jsonl", Begin("one") + Model("gpt-6-sol") + Codex(_now.AddMinutes(-4), 100, 100) + Codex(_now.AddMinutes(-2), 150, 50));
        var usage = new Codex(_folder).Read(_now)!;
        Assert.Equal((2, "gpt-6-sol", "2 minutes"), (usage.Today.Answers, string.Join(", ", usage.Models), Words.Time(usage.Worked)));

        // Three of the other model, of which one is in both.
        Write("sessions/2.jsonl", Begin("two") + Model("gpt-6-luna") + Record(_now.AddMinutes(-1), "a", 30) + Codex(_now.AddMinutes(-1), 30, 30) + Codex(_now, 50, 20));
        usage = new Codex(_folder).Read(_now)!;
        Assert.Equal((4, 2, "4 minutes"), (usage.Today.Answers, usage.Models.Count, Words.Time(usage.Worked)));
        Write("sessions/2.jsonl", Codex(_now, 60, 10));
        Assert.Equal(["gpt-6-luna", "gpt-6-sol"], new Codex(_folder).Read(_now)!.Models);
    }

    /// <summary>A conversation can have totals before anything was answered in it.</summary>
    [Fact]
    public void A_conversation_of_Codex_without_any_use_isnt_the_last_one()
    {
        Write("sessions/2.jsonl", Begin("two") + Model("gpt-6-sol") + Codex(_now, 0, 0));
        var codex = new Codex(_folder);
        Assert.Null(codex.Read(_now));
        Write("sessions/1.jsonl", Begin("one") + Model("gpt-6-luna") + Record(_now.AddHours(-1), "a", 100));
        var usage = codex.Read(_now)!;
        Assert.Equal((_now.AddHours(-1), "gpt-6-luna", 100), (usage.UsedAt, usage.Model, usage.Conversation.Tokens));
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
    [Theory]
    [InlineData(false, 30, 1)]
    [InlineData(true, 37, 2)]
    public void The_first_answer_of_a_day_is_never_lost(bool alsoRecorded, int tokens, int answers)
    {
        var (late, early) = (new DateTimeOffset(DateTime.Today.AddDays(1).AddSeconds(-1)), new DateTimeOffset(DateTime.Today.AddDays(1).AddSeconds(5)));
        Write("sessions/1.jsonl", Begin("one") + Codex(late, 100, 100) + Codex(early, 130, 30) + (alsoRecorded ? Record(early, "a", 7) : ""), early);
        Write("projects/a/1.jsonl", Claude(late, "one", 100) + Claude(early, "two", 30), early);
        var codex = new Codex(_folder);
        var claude = new ClaudeCode(_folder, Plan());
        Assert.Equal((100, 200), (codex.Read(late)!.Today.Count.Tokens, claude.Read(late)!.Today.Count.Tokens));
        var today = codex.Read(early)!.Today;
        Assert.Equal((tokens, answers, 130), (today.Count.Tokens, today.Answers, claude.Read(early)!.Today.Count.Tokens));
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
    public void Moving_a_conversation_to_the_archive_keeps_its_use()
    {
        var path = Write("sessions/day/one.jsonl", Begin("one") + Codex(_now.AddMinutes(-1), 100, 100));
        var codex = new Codex(_folder);
        Assert.Equal(100, codex.Read(_now)!.Today.Count.Tokens);
        Directory.CreateDirectory(Path.Combine(_folder, "archived_sessions"));
        File.Move(path, Path.Combine(_folder, "archived_sessions", "one.jsonl"));
        Write("archived_sessions/one.jsonl", Codex(_now, 120, 20));
        foreach (var reader in new[] { codex, new Codex(_folder) })
        {
            var usage = reader.Read(_now)!;
            Assert.Equal((120, 2, 1), (usage.Today.Count.Tokens, usage.Today.Answers, usage.Conversations));
        }
    }

    [Fact]
    public void A_damaged_line_leaves_the_good_ones_before_and_after_it()
    {
        var path = Write("sessions/one.jsonl", Begin("one") + Record(_now, "a", 100));
        var broken = Encoding.UTF8.GetBytes(Record(_now, "x", 90));
        broken[Array.IndexOf(broken, (byte)'x')] = 0xff;
        using (var file = File.Open(path, FileMode.Append))
        {
            file.Write(broken);
        }

        Write("sessions/one.jsonl", Record(_now, "b", 30));
        Write("projects/here/one.jsonl", Claude(_now, "one", 1));
        var codex = new Codex(_folder);
        Assert.Equal(130, codex.Read(_now)!.Today.Count.Tokens);
        Assert.Equal(101, new ClaudeCode(_folder, Plan()).Read(_now)!.Today.Count.Tokens);
        Write("sessions/one.jsonl", Record(_now, "c", 5));
        Assert.Equal(135, codex.Read(_now)!.Today.Count.Tokens);
    }

    [Fact]
    public void A_search_is_counted_by_its_tool_use_or_its_place()
    {
        const string Search = """{"type":"tool_use","id":"s1","name":"WebSearch"}""";
        var answer = Claude(_now, "one", 5).Replace("\"usage\":", $"\"content\":[{Search}],\"usage\":", StringComparison.Ordinal);
        Write("projects/a/one.jsonl", answer + answer);
        var claude = new ClaudeCode(_folder, Plan());
        string Call(string kind) => $$$"""{"type":"response_item","timestamp":"{{{Text(_now)}}}","payload":{"type":"{{{kind}}}"}}""" + "\n";
        Write("sessions/one.jsonl", Begin("one") + Codex(_now, 100, 100)
            + Call("web_search_call") + Call("web_search_call") + Call("tool_search_call") + Call("image_generation_call"));
        var codex = new Codex(_folder);
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(1, claude.Read(_now)!.Searches);
            var usage = codex.Read(_now)!;
            Assert.Equal((2, 2), (usage.Tools, usage.Searches));
        }
    }

    [Theory]
    [InlineData("claude")]
    [InlineData("codex")]
    public void The_conversation_counts_helpers_only_when_the_day_does(string agent) => OneThread.Run(async () =>
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string[] folders = ["CLAUDE_CONFIG_DIR", "CODEX_HOME", "AIUSAGE_HOME"];
        var before = folders.Select(Environment.GetEnvironmentVariable).ToList();
        var running = AiUsagePlugin.IsRunning;
        try
        {
            foreach (var folder in folders)
            {
                Environment.SetEnvironmentVariable(folder, _folder);
            }

            AiUsagePlugin.IsRunning = _ => true;
            Write("sessions/a.jsonl", Begin("one") + Record(_now, "a", 100, "one"));
            Write("sessions/b.jsonl", Begin("two", Helper) + Begin("one") + Record(_now, "b", 25, "two"));
            Write("sessions/c.jsonl", Begin("three", Helper) + Begin("two") + Record(_now, "c", 5, "three"));
            string From(string line, bool helper) => line.Replace("\"message\":", $"\"sessionId\":\"s1\",\"isSidechain\":{(helper ? "true" : "false")},\"message\":", StringComparison.Ordinal);
            Write("projects/a/one.jsonl", From(Claude(_now, "a", 10, input: 90), false) + From(Claude(_now, "b", 10, input: 20), true));
            await using var t = new TestApp(folder: Path.Combine(_folder, "data"), clock: new FakeTimeProvider(_now));
            Apart.Start(t, new AiUsagePlugin());
            Task<bool> Type(string text) => Commands.TypedAsync(t.App, t.Network.Server, text);
            foreach (var (choice, amount) in new[] { ("on", 130), ("off", 100) })
            {
                Assert.True(await Type("/set standin.count_helpers " + choice));
                Assert.True(await Type($"/aiusage {agent} tokens chattokens -me"));
                Assert.EndsWith($"Tokens today: {amount}, Tokens of this conversation: {amount}", t.App.Announcer.Last, StringComparison.Ordinal);
            }
        }
        finally
        {
            AiUsagePlugin.IsRunning = running;
            for (var i = 0; i < folders.Length; i++)
            {
                Environment.SetEnvironmentVariable(folders[i], before[i]);
            }
        }
    });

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
    [InlineData("claude-opus-4-6", 0)]
    [InlineData("claude-sonnet-4-6", 0)]
    [InlineData("claude-sonnet-4-6[1m]", 1_000_000)]
    [InlineData("claude-opus-4-7", 1_000_000)]
    [InlineData("claude-opus-4-7@20261201", 1_000_000)]
    [InlineData("claude-3-7-sonnet", 0)]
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

    /// <summary>What nobody wrote to for a week is forgotten, unless another file needs it, and read from its beginning when someone does again.</summary>
    [Fact]
    public void Old_files_are_forgotten()
    {
        List<string> seen = [];
        var lines = new NewLines(_folder);
        var needed = "b.jsonl";
        void Read(DateTimeOffset now) => lines.Read(now.AddDays(-1), now.AddDays(-7), (file, line) => seen.Add(Path.GetFileName(file) + " " + Encoding.UTF8.GetString(line.Span)),
            file => seen.Add("forgot " + Path.GetFileName(file)), isNeeded: file => Path.GetFileName(file) == needed);
        Write("a.jsonl", "one\n");
        Write("b.jsonl", "two\n");
        Read(_now);
        Read(_now.AddDays(6));
        Assert.Equal(["a.jsonl one", "b.jsonl two"], seen);
        seen.Clear();
        Read(_now.AddDays(8));
        Assert.Equal(["forgot a.jsonl"], seen);
        needed = "";
        Read(_now.AddDays(8));
        Assert.Equal(["forgot a.jsonl", "forgot b.jsonl"], seen);
        seen.Clear();
        Write("a.jsonl", "three\n", _now.AddDays(9));
        Read(_now.AddDays(9));
        Assert.Equal(["a.jsonl one", "a.jsonl three"], seen);
    }

    /// <summary>One that is gone on from after a long time is still known by what it had.</summary>
    [Fact]
    public void An_old_conversation_of_Codex_that_another_goes_on_from_isnt_forgotten()
    {
        var first = Codex(_now, 100, 100);
        Write("sessions/1.jsonl", Begin("one") + first);
        var codex = new Codex(_folder);
        Assert.Equal(100, codex.Read(_now)!.Today.Count.Tokens);

        // The copy has times of its own, so only the totals tell that it is one.
        var later = _now.AddDays(6);
        Write("sessions/2.jsonl", Begin("two") + Begin("one") + Codex(later, 100, 100) + Codex(later, 107, 7), later);
        Assert.Equal(7, codex.Read(later)!.Today.Count.Tokens);
        later = _now.AddDays(9);
        Write("sessions/2.jsonl", Codex(later, 110, 3), later);
        Assert.Equal(3, codex.Read(later)!.Today.Count.Tokens);
        Write("sessions/3.jsonl", Begin("three") + Begin("one") + Codex(later, 100, 100) + Codex(later, 109, 9), later);
        Assert.Equal(12, codex.Read(later)!.Today.Count.Tokens);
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
    [InlineData("claude-opus-4-6[1m]", "Opus 4.6")]
    [InlineData("claude-sonnet-4-6@20261001", "Sonnet 4.6")]
    [InlineData("claude-", "claude-")]
    [InlineData("gpt-6-luna", "gpt-6-luna")]
    [InlineData("", "")]
    public void Models_are_named_as_people_do(string id, string name) => Assert.Equal(name, Words.Model(id));

    [Fact]
    public void A_full_limit_is_told_of_once_until_it_starts_again()
    {
        var warned = new Dictionary<(string, string), (DateTimeOffset? Resets, double Percent)>();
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

    [Fact]
    public void Lengths_of_time_are_in_words() => Assert.Equal(["a moment", "1 minute", "59 minutes", "1 hour", "23 hours", "5 days"],
        new[] { 0.5, 1, 59.9, 60, 1439, 7300 }.Select(m => Words.Of(TimeSpan.FromMinutes(m))));

    /// <summary>All of it against a server that is part of the test.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_usage_menu_uses_its_own_command(bool script) => OneThread.Run(async () =>
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var home = Environment.GetEnvironmentVariable("CODEX_HOME");
        var running = AiUsagePlugin.IsRunning;
        Environment.SetEnvironmentVariable("CODEX_HOME", Path.Combine(_folder, "codex"));
        AiUsagePlugin.IsRunning = p => p == "codex";
        try
        {
            var clock = new FakeTimeProvider(_now);
            Write("codex/sessions/one.jsonl", Model("gpt-6-luna") + Codex(_now, 2500, 2500));
            using var server = new ScriptedServer();
            await using var t = new TestApp(server.Config("#a"), folder: Path.Combine(_folder, "data"), clock: clock) { Server = server };
            await PluginTests.OtherCommand(t, script, "aiusage");
            Apart.Start(t, new AiUsagePlugin());
            var connecting = t.Network.ConnectAsync();
            await server.Accept();
            await server.Expect("JOIN");
            await server.Send(":me!u@h JOIN #a", ":s 353 me = #a :me", ":s 366 me #a :End");
            await connecting;
            await t.Until(() => t.Network.Find("#a") is { IsIn: true }, "the channel");
            var a = t.Conversation("#a");
            t.App.Current = a;
            var since = server.Received.Count;
            var before = t.Listener.Said.Count;
            PluginTests.Choose(t, a, "hear_aiusage");
            await t.Until(() => t.Listener.Said.Count > before || a.Lines.Any(l => l.Text.Contains("Other command", StringComparison.Ordinal)), "the private answer");
            Assert.Contains("using Codex", t.App.Announcer.Last, StringComparison.Ordinal);
            Assert.DoesNotContain(await server.Rest(t, since), l => l.StartsWith("PRIVMSG ", StringComparison.Ordinal));
            PluginTests.Choose(t, a, "tell_aiusage");
            Assert.Contains("using Codex", await server.Expect("PRIVMSG #a"), StringComparison.Ordinal);
        }
        finally
        {
            AiUsagePlugin.IsRunning = running;
            Environment.SetEnvironmentVariable("CODEX_HOME", home);
        }
    });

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
            int Sent() => t.App.AllConversations.Where(c => c.Parts.Count == 0).Sum(c => c.Lines.Count(l => l.Kind == LineKind.Action));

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
            Write("codex/sessions/2.jsonl", Model("gpt-6-sol") + Codex(clock.GetUtcNow(), 1, 1, Primary(40, 10080, _now.AddDays(3).AddMinutes(1))));
            await Pass(TimeSpan.FromMinutes(6));
            await t.Until(() => Variables.Fill("$aiusage.model", t.Network) == "gpt-6-sol", "the new model");
            Write("codex/sessions/1.jsonl", Codex(clock.GetUtcNow(), 2510, 10, Primary(40, 10080, _now.AddDays(3).AddMinutes(1))));
            Assert.True(await Type("/aiusage -me"));
            const string Told = "PRIVMSG #a :\u0001ACTION is using Codex with gpt-6-luna, 40% of this week's limit, 2.5K tokens today\u0001";
            Assert.True(await Type("/aiusage"));
            Assert.Equal(Told, await server.Expect("PRIVMSG"));

            // The user is told once when a limit gets full, and nobody else is. That the numbers are read all the time, as for the status bar, doesn't put it off.
            Assert.True(await Type("/set AiUsage.warn_at 40"));
            for (var i = 0; i < 6; i++)
            {
                Assert.True(await Type("/aiusage list"));
                await Pass(TimeSpan.FromMinutes(1));
            }

            Assert.Single(channel.Lines, l => l.Text == "Codex: you have used 40% of this week's limit. It starts again in 2 days");

            // Once where it is wanted, and not again while nothing more is used.
            Assert.True(await Type("/aiusage auto on"));
            Assert.Equal("! Your AI usage is announced in #a while you work, at most every 60 minutes", t.Listener.Said[^1]);
            Assert.True(await Type("/buffer new pets #a #b"));
            Assert.True(await Type("/aiusage auto list"));
            Assert.Equal("! Your AI usage is announced in 1 place", t.Listener.Said[^1]);
            await Pass(TimeSpan.FromMinutes(1));
            await t.Until(() => Sent() == 2, "the first announcement");
            Assert.StartsWith("PRIVMSG #a ", await server.Expect("PRIVMSG"), StringComparison.Ordinal);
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
            // Never back to the folders of the user of this computer, since other tests load it too.
            for (var i = 0; i < folders.Length; i++)
            {
                Environment.SetEnvironmentVariable(folders[i], before[i]);
            }
        }
    });
}
