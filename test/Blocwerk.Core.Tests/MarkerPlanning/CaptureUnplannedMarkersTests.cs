// <copyright file="CaptureUnplannedMarkersTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Capture;
using Blocwerk.Core.MarkerPlanning;

namespace Blocwerk.Core.Tests.MarkerPlanning;

/// <summary>
/// Detection options for historical marker layouts.
/// </summary>
public class CaptureUnplannedMarkersTests
{
    private static readonly WallMarkerLayout Attic = WallMarkerLayout.FromPlan(WallMarkerLayoutTests.LoadPlan("attic-plan.json"));

    [Fact]
    public void WithAPlan_EveryDictionaryIdIsDecoded_WithoutOne_OnlyTheLegacyIds()
    {
        Assert.True(CaptureUnplannedMarkers.DetectionOptions(Attic).AllowedIds.SetEquals(Enumerable.Range(0, 50)));
        Assert.Equal(Attic.DetectionOptions.MinQuietZoneContrast, CaptureUnplannedMarkers.DetectionOptions(Attic).MinQuietZoneContrast);
        var legacy = WallMarkerLayout.Legacy(125);
        Assert.Same(legacy.DetectionOptions.AllowedIds, CaptureUnplannedMarkers.DetectionOptions(legacy).AllowedIds);
    }
}
