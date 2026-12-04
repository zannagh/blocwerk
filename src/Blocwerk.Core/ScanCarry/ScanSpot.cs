// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.ScanCarry;

/// <summary>Where a hold is on the wall model, and its size there.</summary>
/// <param name="PanelId">The panel row it is on (two holds are compared on one photo only).</param>
/// <param name="FacetId">The facet; null without a wall position.</param>
/// <param name="A">Along the facet, mm.</param>
/// <param name="B">Up the facet, mm.</param>
/// <param name="HalfMm">Half its size, mm; null when not measured.</param>
public sealed record ScanSpot(Guid? PanelId, string? FacetId, double A, double B, double? HalfMm)
{
    /// <summary>Distance on one facet, mm.</summary>
    public double DistanceTo(double a, double b) => Math.Sqrt(((A - a) * (A - a)) + ((B - b) * (B - b)));
}
