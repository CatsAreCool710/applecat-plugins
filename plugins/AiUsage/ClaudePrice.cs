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

using System.Text.Json;

namespace AiUsage;

/// <summary>What a model costs per million tokens when it is paid by use. Claude Code keeps the prices in its settings.</summary>
internal sealed record ClaudePrice(double Input, double Output, double Write, double WriteHour, double Repeated, double Search)
{
    private ClaudePrice? _fast;
    private ClaudePrice? _long;
    private long _longFrom;

    public static ClaudePrice? Read(JsonElement? from)
    {
        if (from.In("inputTokens").Fraction() is not { } input || from.In("outputTokens").Fraction() is not { } output || from.In("promptCacheReadTokens").Fraction() is not { } repeated
            || from.In("promptCacheWriteTokens").Fraction() is not { } write)
        {
            return null;
        }

        return new(input, output, write, from.In("promptCacheWrite1hTokens").Fraction() ?? write, repeated, from.In("webSearchRequests").Fraction() ?? 0)
        {
            _fast = Read(from.In("fast")),
            _long = Read(from.In("longPrompt")),
            _longFrom = from.In("longPrompt").In("abovePromptTokens").Number(),
        };
    }

    /// <summary>What one answer would cost, in dollars.</summary>
    public double Of(JsonElement? usage)
    {
        var (input, written, repeated) = (usage.In("input_tokens").Number(), usage.In("cache_creation_input_tokens").Number(), usage.In("cache_read_input_tokens").Number());
        var price = usage.In("speed").Text() == "fast" && _fast is not null ? _fast : _long is not null && input + written + repeated > _longFrom ? _long : this;
        var hour = Math.Min(written, usage.In("cache_creation").In("ephemeral_1h_input_tokens").Number());
        var cost = ((input * price.Input) + (usage.In("output_tokens").Number() * price.Output) + ((written - hour) * price.Write) + (hour * price.WriteHour) + (repeated * price.Repeated)) / 1_000_000;
        return (cost * (usage.In("inference_geo").Text() == "us" ? 1.1 : 1)) + (usage.In("server_tool_use").In("web_search_requests").Number() * price.Search);
    }
}
