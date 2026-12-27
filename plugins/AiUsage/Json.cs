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

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;

namespace AiUsage;

/// <summary>Reads what may not be there, or be something else in another version of the tool.</summary>
internal static class Json
{
    public static JsonElement? In(this JsonElement? from, string name) =>
        from is { ValueKind: JsonValueKind.Object } it && it.TryGetProperty(name, out var found) && found.ValueKind != JsonValueKind.Null ? found : null;

    public static string Text(this JsonElement? from) => from is { ValueKind: JsonValueKind.String } it ? it.GetString()! : "";

    public static long Number(this JsonElement? from) => from is { ValueKind: JsonValueKind.Number } it && it.TryGetInt64(out var number) ? number : 0;

    public static double? Fraction(this JsonElement? from) => from is { ValueKind: JsonValueKind.Number } it && it.TryGetDouble(out var number) ? number : null;

    public static DateTimeOffset? Time(this JsonElement? from) =>
        DateTimeOffset.TryParse(from.Text(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? time : null;

    public static bool TryParse(ReadOnlyMemory<byte> text, [NotNullWhen(true)] out JsonDocument? found)
    {
        try
        {
            found = JsonDocument.Parse(text);
            return true;
        }
        catch (JsonException)
        {
            found = null;
            return false;
        }
    }
}
