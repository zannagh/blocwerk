// <copyright file="CaptureUnplannedMarkers.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.MarkerPlanning;

namespace Blocwerk.Core.Capture;

/// <summary>
/// Dictionary used for legacy photo detections.
/// </summary>
public static class CaptureUnplannedMarkers
{
    /// <summary>Ids of DICT_4X4_50, the dictionary every plan prints from.</summary>
    public const int DictionarySize = 50;

    private static readonly IReadOnlySet<int> DictionaryIds = Enumerable.Range(0, DictionarySize).ToHashSet();

    /// <summary>Detection options of a capture photo: every dictionary id with a plan, the legacy ids without one.</summary>
    /// <param name="layout">The capture's marker layout.</param>
    public static MarkerDetectionOptions DetectionOptions(WallMarkerLayout layout) => layout.IsFromPlan
        ? layout.DetectionOptions with { AllowedIds = DictionaryIds }
        : layout.DetectionOptions;
}
