// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms.Map;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>The parts of a floor as gym-map-draw.js takes them, for every page that draws one.</summary>
internal static class GymMapDrawing
{
    public static double[][]? Points(IReadOnlyList<GymMapPoint>? points) => points?.Select(p => new[] { p.X, p.Y }).ToArray();

    public static object[] Walls(GymMapFloor floor) =>
        [.. floor.Walls.Select(w => new { Points = Points(w.Points), Thickness = w.Thickness?.ToString().ToLowerInvariant() })];

    public static object[] Areas(IReadOnlyList<GymMapArea>? areas) => [.. (areas ?? []).Select(a => new { Points = Points(a.Points) })];

    public static object[] Stairs(GymMapFloor floor) => [.. (floor.Stairs ?? []).Select(s => new { s.X, s.Y, s.Width, s.Height, s.Turn })];
}
