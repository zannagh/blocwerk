// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>What the tests ask of a schema in the API description: whether it says anything, and whether a value fits it.</summary>
internal static class AnswerSchema
{
    private static readonly string[] Alternatives = ["oneOf", "anyOf", "allOf"];

    /// <summary>Whether the schema says something: not for none, "anything", or an object without a field.</summary>
    /// <param name="schema">The schema, or null for none.</param>
    /// <returns>True when a client learns what the value looks like.</returns>
    public static bool HasContent(JsonNode? schema) => schema is not null && HasContent(schema, []);

    /// <summary>
    /// How <paramref name="value"/> differs from <paramref name="schema"/>. Stricter than a validator: a field the schema does
    /// not name is a difference too, because the contract check cannot see it go.
    /// </summary>
    /// <param name="schema">The described schema.</param>
    /// <param name="value">What the server sent.</param>
    /// <param name="at">Where in the answer the value stands.</param>
    /// <returns>The first difference, or null.</returns>
    public static string? Mismatch(JsonNode schema, JsonElement value, string at = "$")
    {
        schema = Resolve(schema);
        foreach (var alternatives in Alternatives.Select(a => schema[a]).OfType<JsonArray>())
        {
            // The description writes "this type or null" as alternatives; it has no allOf with several parts.
            var differences = alternatives.Select(a => Mismatch(a!, value, at)).ToList();
            return differences.Contains(null) ? null : differences[^1];
        }

        var types = Types(schema);
        if (types.Count > 0 && !types.Any(t => Fits(t, value)))
        {
            return $"{at} is {value.ValueKind}, described as {string.Join(" or ", types)}";
        }

        return value.ValueKind switch
        {
            JsonValueKind.Object => ObjectMismatch(schema, value, at),
            JsonValueKind.Array when schema["items"] is { } items => value.EnumerateArray()
                .Select((item, i) => Mismatch(items, item, $"{at}[{i}]")).FirstOrDefault(m => m is not null),
            JsonValueKind.String when schema["enum"] is JsonArray names && !names.Any(n => (string?)n == value.GetString()) =>
                $"{at} is \"{value.GetString()}\", which is not one of the described names",
            JsonValueKind.Number when schema["enum"] is JsonArray => $"{at} is Number, described by names",
            _ => null,
        };
    }

    private static string? ObjectMismatch(JsonNode schema, JsonElement value, string at)
    {
        var properties = schema["properties"] as JsonObject;
        foreach (var field in value.EnumerateObject())
        {
            var described = properties?[field.Name] ?? schema["additionalProperties"] as JsonObject;
            if (described is null)
            {
                return $"{at}.{field.Name} is not described";
            }

            if (Mismatch(described, field.Value, $"{at}.{field.Name}") is { } difference)
            {
                return difference;
            }
        }

        var missing = (schema["required"] as JsonArray)?.Select(r => (string)r!).FirstOrDefault(r => !value.TryGetProperty(r, out _));
        return missing is null ? null : $"{at}.{missing} is described as always there, and is missing";
    }

    private static bool HasContent(JsonNode schema, IReadOnlyList<string> within)
    {
        if ((string?)schema["$ref"] is { } reference)
        {
            // A type that contains itself has said something by then.
            return within.Contains(reference) || HasContent(Resolve(schema), [.. within, reference]);
        }

        foreach (var alternatives in Alternatives.Select(a => schema[a]).OfType<JsonArray>())
        {
            return alternatives.Where(a => (string?)(a!["type"] as JsonValue) != "null").All(a => HasContent(a!, within));
        }

        var types = Types(schema);
        if (types.Contains("array"))
        {
            return schema["items"] is { } items && HasContent(items, within);
        }

        if (types.Contains("object"))
        {
            return schema["properties"] is JsonObject { Count: > 0 }
                || (schema["additionalProperties"] is JsonObject values && HasContent(values, within));
        }

        return types.Count > 0 || schema["enum"] is not null;
    }

    private static JsonNode Resolve(JsonNode schema) =>
        (string?)schema["$ref"] is { } reference ? ApiDocument.Schemas[reference.Split('/')[^1]]! : schema;

    private static IReadOnlyList<string> Types(JsonNode schema) => schema["type"] switch
    {
        JsonArray several => [.. several.Select(t => (string)t!)],
        { } one => [(string)one!],
        null => [],
    };

    private static bool Fits(string type, JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => type == "null",
        JsonValueKind.True or JsonValueKind.False => type == "boolean",
        JsonValueKind.Number => type == "number" || (type == "integer" && value.TryGetInt64(out _)),
        JsonValueKind.String => type == "string",
        JsonValueKind.Array => type == "array",
        _ => type == "object",
    };
}
