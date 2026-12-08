// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Redetect;

namespace Blocwerk.Web.Controllers;

/// <summary>One fresh detection of a re-detect plan, as its proposals' cards draw it.</summary>
/// <param name="Index">Its index, as a proposal's <c>detections</c> name it.</param>
/// <param name="X">Centre across the panel photo, 0..1.</param>
/// <param name="Y">Centre down the panel photo, 0..1.</param>
/// <param name="Radius">Radius in photo widths.</param>
/// <param name="ShapePoints">The detected outline (offsets from the centre), or null for a circle.</param>
/// <param name="Color">The colour read from the photo, if any.</param>
public sealed record DeviceRedetectDetection(int Index, double X, double Y, double Radius, List<ShapePoint>? ShapePoints, string? Color)
{
    /// <summary>The detection at <paramref name="index"/>.</summary>
    public static DeviceRedetectDetection From(RedetectDetection detection, int index) =>
        new(index, detection.Shape.X, detection.Shape.Y, detection.Shape.Radius, detection.Shape.ShapePoints, detection.Color);
}
