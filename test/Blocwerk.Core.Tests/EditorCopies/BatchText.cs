// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections;
using System.Globalization;
using System.Reflection;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// What a save sends, as text. Every plain field of a hold that is not at its default is named, found by reflection, so a
/// field added to <see cref="Hold"/> later is in the text as soon as something sets it.
/// </summary>
internal static class BatchText
{
    /// <summary>The whole batch.</summary>
    public static string Of(WallPhotoEditor.BatchChanges batch)
    {
        var lines = new List<string>();
        foreach (var property in Fields(typeof(WallPhotoEditor.BatchChanges)))
        {
            var value = property.GetValue(batch);
            lines.Add($"  {property.Name}: {(value is IEnumerable<Hold> holds ? string.Concat(holds.Select(h => "\n    " + Of(h))) : Plain(value))}");
        }

        return "\n" + string.Join('\n', lines);
    }

    /// <summary>One hold.</summary>
    public static string Of(Hold hold)
    {
        var untouched = new Hold { Id = hold.Id };
        return string.Join(' ', Fields(typeof(Hold))
            .Select(p => (p.Name, Now: Plain(p.GetValue(hold)), Before: Plain(p.GetValue(untouched))))
            .Where(f => f.Name == nameof(Hold.Id) || f.Now != f.Before)
            .Select(f => $"{f.Name}={f.Now}"));
    }

    // Not the wall, the panel and the boulders a hold may drag along.
    private static IEnumerable<PropertyInfo> Fields(Type type) => type.GetProperties()
        .Where(p => p.GetIndexParameters().Length == 0 && p.Name != "EqualityContract")
        .Where(p => type != typeof(Hold) || !(p.PropertyType == typeof(Wall) || p.PropertyType == typeof(WallPanel) || p.Name == nameof(Hold.BoulderHolds)))
        .OrderBy(p => p.Name, StringComparer.Ordinal);

    private static string Plain(object? value) => value switch
    {
        null => "-",
        string text => $"\"{text}\"",
        ShapePoint point => $"{Plain(point.Dx)},{Plain(point.Dy)}",
        IEnumerable many => $"[{string.Join(' ', many.Cast<object?>().Select(Plain))}]",
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString()!,
    };
}
