// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>Trims the texts and rounds the sizes and points of a map as it comes in; a list that was left out is an empty one.</summary>
internal static class GymMapCleaning
{
    public static GymMapDocument Clean(GymMapDocument document) =>
        new([.. (document.Floors ?? []).Select(Floor)], document.Removed is { Count: > 0 } removed ? [.. removed] : null);

    private static GymMapFloor Floor(GymMapFloor floor) => floor with
    {
        Name = floor.Name?.Trim() ?? string.Empty,
        Width = Round(floor.Width),
        Height = Round(floor.Height),
        Outline = floor.Outline is null ? null : Points(floor.Outline),
        Walls = [.. (floor.Walls ?? []).Select(l => l with { Points = Points(l.Points) })],
        Sections = [.. (floor.Sections ?? []).Select(s => s with { Name = s.Name?.Trim(), Points = s.Points is null ? null : Points(s.Points) })],
        Labels = [.. (floor.Labels ?? []).Select(l => l with { Text = l.Text?.Trim() ?? string.Empty, X = Round(l.X), Y = Round(l.Y) })],
    };

    private static IReadOnlyList<GymMapPoint> Points(IReadOnlyList<GymMapPoint>? points) =>
        [.. (points ?? []).Select(p => new GymMapPoint(Round(p.X), Round(p.Y)))];

    private static double Round(double value) => Math.Round(value, 3);
}
