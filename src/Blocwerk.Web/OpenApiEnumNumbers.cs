// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Text.Json.Serialization;
using Blocwerk.Core.Enums;
using Microsoft.OpenApi;

namespace Blocwerk.Web;

/// <summary>
/// Enums that some fields carry by name and others as a number. The generator gives an enum one schema, which cannot say
/// both, so the number gets a schema of its own: <c>HoldCategory</c> the names, <c>HoldCategoryNumber</c> the number.
/// </summary>
internal static class OpenApiEnumNumbers
{
    // The generator's key for a schema's name under components.
    private const string SchemaName = "x-schema-id";

    private static readonly Lazy<IReadOnlySet<Type>> Named = new(FindNamed);

    /// <summary>
    /// The enums a field carries by name because of a converter on that field. One with the converter on the enum itself is
    /// a name everywhere, and one without any a number everywhere: those keep their schema.
    /// </summary>
    public static IReadOnlySet<Type> NamedByField => Named.Value;

    /// <summary>Names the number form of such an enum apart. Leaves every other schema as it is.</summary>
    /// <param name="schema">The schema as generated.</param>
    /// <param name="type">The type it describes.</param>
    public static void Separate(OpenApiSchema schema, Type type)
    {
        var enumType = Nullable.GetUnderlyingType(type) ?? type;
        if (NamedByField.Contains(enumType) && schema.Enum is not { Count: > 0 } && schema.Metadata?.ContainsKey(SchemaName) == true)
        {
            schema.Metadata[SchemaName] = enumType.Name + "Number";
        }
    }

    private static HashSet<Type> FindNamed() =>
    [
        .. new[] { typeof(OpenApiEnumNumbers).Assembly, typeof(LookOverAnswer).Assembly }
            .SelectMany(a => a.GetTypes())
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(p => p.IsDefined(typeof(JsonConverterAttribute), inherit: false))
            .Select(p => Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType)
            .Where(t => t.IsEnum && !t.IsDefined(typeof(JsonConverterAttribute), inherit: false)),
    ];
}
