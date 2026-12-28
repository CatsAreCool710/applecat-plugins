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
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using AppleCat.Core;

namespace RoomTemps;

/// <summary>
/// Asks Sensibo what its controllers measured. It only ever reads: a key can do everything with an
/// account, so nothing here changes anything, and the key goes to no other site and in no address.
/// </summary>
internal sealed class Sensibo : IDisposable
{
    /// <summary>Only what is told. Sensibo would send the address of the house too.</summary>
    private static readonly Uri _rooms = new("https://home.sensibo.com/api/v2/users/me/pods?fields=id,room,measurements,acState,connectionStatus,temperatureUnit,smartMode,filtersCleaning");

    /// <summary>Where the user signs in and makes a key.</summary>
    public static readonly Uri SignInPage = new("https://home.sensibo.com/me/api");

    public const string NoKey = "Sensibo needs an API key. /roomtemp signin opens the page to get one, and takes it";
    public const string WrongKey = "Sensibo didn't accept the API key. /roomtemp signin opens the page to get another";

    /// <summary>What it asks with. It can stand for the site in a test.</summary>
    internal static Func<HttpMessageHandler> Handler { get; set; } = static () => new SocketsHttpHandler
    {
        // Another site that it is sent on to would get the key as well.
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10),
    };

    private HttpClient? _web;
    private HttpMessageHandler? _handler;
    private DateTimeOffset _notBefore;

    public void Dispose()
    {
        _web?.Dispose();
        _handler?.Dispose();
    }

    private HttpClient Client()
    {
        var web = Download.Client(_handler = Handler());
        web.MaxResponseContentBufferSize = 4 * 1024 * 1024;
        return web;
    }

    /// <summary>The rooms, or what went wrong.</summary>
    public Task<(IReadOnlyList<Room>? Rooms, string? Problem)> AskAsync(string key, TimeProvider clock) =>
        AskAsync(_rooms, key, clock, static (text, now) => Read(text, now));

    /// <summary>The lowest and highest of a room since midnight where the user is, or what went wrong. Both are null for a day without readings.</summary>
    public Task<(Extremes? Today, string? Problem)> AskTodayAsync(string id, string key, TimeProvider clock) =>
        AskAsync(new Uri($"https://home.sensibo.com/api/v2/pods/{Uri.EscapeDataString(id)}/historicalMeasurements?days=1"), key, clock, (text, now) => ReadToday(text, now, clock.LocalTimeZone));

    private async Task<(T? Answer, string? Problem)> AskAsync<T>(Uri what, string key, TimeProvider clock, Func<string, DateTimeOffset, T?> read) where T : class
    {
        var now = clock.GetUtcNow();
        if (key.Length == 0)
        {
            return (null, NoKey);
        }

        if (!key.All(char.IsAsciiLetterOrDigit))
        {
            return (null, WrongKey);
        }

        if (now < _notBefore)
        {
            return (null, Later(_notBefore - now));
        }

        try
        {
            using var question = new HttpRequestMessage(HttpMethod.Get, what);
            question.Headers.Add("X-Api-Key", key);
            question.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            using var answer = await (_web ??= Client()).SendAsync(question);
            switch (answer.StatusCode)
            {
                case HttpStatusCode.OK:
                    return (read(await answer.Content.ReadAsStringAsync(), clock.GetUtcNow()), null);
                case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden:
                    return (null, WrongKey);
                case HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable:
                    var after = answer.Headers.RetryAfter;
                    var wait = after?.Delta ?? after?.Date - now ?? TimeSpan.FromMinutes(5);
                    wait = TimeSpan.FromSeconds(Math.Clamp(wait.TotalSeconds, 60, 3600));
                    _notBefore = now + wait;
                    return (null, Later(wait));
                default:
                    return (null, $"Sensibo couldn't tell the temperatures. Its answer was {(int)answer.StatusCode}");
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            return (null, "Sensibo can't be reached");
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            return (null, "Sensibo's answer wasn't understood");
        }
    }

    private static string Later(TimeSpan wait) =>
        (int)Math.Ceiling(wait.TotalMinutes) is var minutes && minutes == 1 ? "Sensibo is busy. Try again in a minute" : $"Sensibo is busy. Try again in {minutes} minutes";

    /// <summary>Sensibo gives the last 24 hours, and what is from yesterday doesn't count.</summary>
    internal static Extremes? ReadToday(string text, DateTimeOffset now, TimeZoneInfo where)
    {
        using var all = JsonDocument.Parse(text);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, where).DateTime);
        if (Part(all.RootElement, "result") is not { } result || !result.TryGetProperty("temperature", out var readings) || readings.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var ofToday = readings.EnumerateArray()
            .Where(r => r.ValueKind == JsonValueKind.Object && DateTimeOffset.TryParse(Text(r, "time"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)
                && DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, where).DateTime) == today)
            .Select(r => Number(r, "value") ?? Number(r, "temperature")).OfType<double>().ToList();
        return ofToday.Count == 0 ? null : new(today, ofToday.Min(), ofToday.Max(), now);
    }

    /// <summary>A controller without a temperature, such as one that was never connected, is left out.</summary>
    internal static IReadOnlyList<Room> Read(string text, DateTimeOffset now)
    {
        using var all = JsonDocument.Parse(text);
        var rooms = new List<Room>();
        foreach (var it in all.RootElement.GetProperty("result").EnumerateArray())
        {
            if (Part(it, "measurements") is not { } measured || Number(measured, "temperature") is not { } temperature)
            {
                continue;
            }

            var id = Text(it, "id") ?? "";
            var name = Part(it, "room") is { } room && Text(room, "name") is { } given ? Clean(given) : "";
            var ago = Part(measured, "time") is { } time ? Number(time, "secondsAgo") ?? 0 : 0;
            rooms.Add(new(
                id, name.Length > 0 ? name : "a room", temperature, Number(measured, "humidity"), Number(measured, "feelsLike"),
                Text(it, "temperatureUnit") == "F" ? "F" : "C",
                Part(it, "acState") is { } state ? Conditioner(state) : null,
                now - TimeSpan.FromSeconds(Math.Clamp(ago, 0, 1e9)),
                Part(it, "connectionStatus") is not { } connection || !connection.TryGetProperty("isAlive", out var alive) || alive.ValueKind != JsonValueKind.False,
                Part(it, "smartMode") is { } react && react.TryGetProperty("enabled", out var isOn) && isOn.ValueKind is JsonValueKind.True or JsonValueKind.False
                    ? new(isOn.ValueKind == JsonValueKind.True, (Text(react, "type") ?? "temperature").ToLowerInvariant(), Number(react, "lowTemperatureThreshold"), Number(react, "highTemperatureThreshold")) : null,
                Part(it, "filtersCleaning") is { } filters && filters.TryGetProperty("shouldCleanFilters", out var should) && should.ValueKind == JsonValueKind.True));
        }

        return [.. rooms.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static Conditioner? Conditioner(JsonElement state) =>
        state.TryGetProperty("on", out var on) && on.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? new(on.ValueKind == JsonValueKind.True, Text(state, "mode") ?? "",
                Number(state, "targetTemperature") is { } target ? Text(state, "temperatureUnit") == "F" ? Words.ToCelsius(target) : target : null,
                Clean(Text(state, "fanLevel") ?? "").Replace('_', ' '))
            : null;

    private static JsonElement? Part(JsonElement of, string name) => of.TryGetProperty(name, out var it) && it.ValueKind == JsonValueKind.Object ? it : null;

    private static string? Text(JsonElement of, string name) => of.TryGetProperty(name, out var it) && it.ValueKind == JsonValueKind.String ? it.GetString() : null;

    private static double? Number(JsonElement of, string name) => of.TryGetProperty(name, out var it) && it.ValueKind == JsonValueKind.Number ? it.GetDouble() : null;

    /// <summary>The user chose the name, but it still goes into a message, so it has no control codes and an end.</summary>
    private static string Clean(string name)
    {
        var clean = string.Concat(name.Where(c => !char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format)).Trim();
        return clean.Length > 60 ? clean[..60].Trim() : clean;
    }
}
