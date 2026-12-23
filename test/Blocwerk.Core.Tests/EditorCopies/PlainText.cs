// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections;
using System.Globalization;
using System.Reflection;
using Blocwerk.Core.Entities;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>What the page hands to somebody else, as text: a value as it is, an object by its fields, a reference by its kind.</summary>
internal static class PlainText
{
    /// <summary>A call: its name and what went with it.</summary>
    public static string Call(string name, IEnumerable<object?> given) =>
        $"{name}({string.Join(", ", given.Where(a => a is not CancellationToken).Select(Of))})";

    /// <summary>One value.</summary>
    public static string Of(object? value) => value switch
    {
        null => "-",
        string text => $"\"{text}\"",
        Hold hold => $"{{{BatchText.Of(hold)}}}",
        ShapePoint point => $"{Of(point.Dx)},{Of(point.Dy)}",
        ElementReference => "{element}",
        IJSObjectReference => "{script}",
        Delegate => "{callback}",
        IEnumerable many => $"[{string.Join(' ', many.Cast<object?>().Select(Of))}]",
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        _ when PageOf(value) is { } page => $"{{{page.GetType().Name}}}",
        _ when HasFieldsToShow(value.GetType()) => Fields(value),
        _ => value.ToString()!,
    };

    /// <summary>The object behind a reference the page gives to a script, or null when <paramref name="value"/> is none.</summary>
    public static object? PageOf(object? value) =>
        value?.GetType() is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(DotNetObjectReference<>)
            ? type.GetProperty(nameof(DotNetObjectReference<object>.Value))!.GetValue(value)
            : null;

    private static bool HasFieldsToShow(Type type) =>
        type.Namespace?.StartsWith("Blocwerk.", StringComparison.Ordinal) == true || type.Name.Contains("AnonymousType", StringComparison.Ordinal);

    private static string Fields(object value) => "{" + string.Join(' ', value.GetType()
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.GetIndexParameters().Length == 0 && p.Name != "EqualityContract")
        .OrderBy(p => p.Name, StringComparer.Ordinal)
        .Select(p => $"{p.Name}={Of(p.GetValue(value))}")) + "}";
}
