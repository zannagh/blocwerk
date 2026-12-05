// <copyright file="NearestDetectionDiagnostics.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Core.Refresh.Diagnostics;

/// <summary>
/// For an old hold the matcher found no detection for: the staged detection nearest to where the old hold should be on the
/// new photo (the matcher's warp), and what became of it.
/// </summary>
/// <param name="DetectionId">The detection.</param>
/// <param name="DistancePx">Its distance from the predicted spot, pixels of the new photo.</param>
/// <param name="OldRadiusPx">The old hold's radius on the new photo, to compare the distance with.</param>
/// <param name="Status">The discard reason when the update leaves it out, "paired with another old hold", or "not paired".</param>
public sealed record NearestDetectionDiagnostics(Guid DetectionId, double DistancePx, double OldRadiusPx, string Status);
