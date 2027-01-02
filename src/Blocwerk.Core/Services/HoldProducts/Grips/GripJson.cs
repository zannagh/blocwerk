// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.HoldProducts.Grips;

/// <summary>Grips as stored, and whether two are the same. None and an empty list are the same.</summary>
internal static class GripJson
{
    public static string? Write(IReadOnlyList<ShapeGrip>? grips) =>
        grips is { Count: > 0 } ? JsonSerializer.Serialize(grips) : null;

    public static List<ShapeGrip>? Read(string? stored) =>
        stored is null ? null : JsonSerializer.Deserialize<List<ShapeGrip>>(stored);

    public static bool Same(IReadOnlyList<ShapeGrip>? a, IReadOnlyList<ShapeGrip>? b) => Write(a) == Write(b);

    /// <summary>The paints these grips name.</summary>
    public static IEnumerable<string> Paints(IEnumerable<ShapeGrip>? grips) =>
        (grips ?? []).SelectMany(g => g.Surfaces).Select(s => s.PaintSha);
}
