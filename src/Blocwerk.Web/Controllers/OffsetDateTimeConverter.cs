// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// A time that names its offset (<c>Z</c> or <c>+01:00</c>). Without one the server would guess its own time zone, so
/// such a value is refused.
/// </summary>
public sealed partial class OffsetDateTimeConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String || !EndsInOffset().IsMatch(reader.GetString()!)
            || !reader.TryGetDateTimeOffset(out var time))
        {
            throw new JsonException("Expected an ISO 8601 time with Z or an offset.");
        }

        return time;
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);

    [GeneratedRegex(@"T.*(Z|[+-]\d{2}:\d{2})$")]
    private static partial Regex EndsInOffset();
}
