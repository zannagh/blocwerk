// <copyright file="CaptureRetiredMarkersTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using System.Text.Json;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.MarkerPlanning;

namespace Blocwerk.Core.Tests.MarkerPlanning;

/// <summary>
/// Retired ids remain flagged when reading old photos.
/// </summary>
public class CaptureRetiredMarkersTests
{
    /// <summary>The Attic's plan with marker 14 printed as 17, as plans made before the retirement may have it.</summary>
    private static readonly WallMarkerLayout PlanWith17 = WallMarkerLayout.FromPlan(AtticMarkerPlan.Plan with
    {
        Markers = AtticMarkerPlan.Plan.Markers.Select(m => m.Id == 14 ? m with { Id = 17 } : m).ToList(),
    });

    [Fact]
    public async Task AFreshDetectionOf17_IsStoredIgnored_TheOthersAreKept()
    {
        var detector = new FakeMarkerDetectionService(3, 17, 20);

        var markers = await CaptureMarkerDetection.DetectAsync(detector, [1], WallMarkerLayout.Legacy(125), null, CancellationToken.None);

        Assert.Equal([3, 20], markers.Where(m => m.Ignored is null).Select(m => m.Id));
        var retired = Assert.Single(markers, m => m.Id == 17);
        Assert.Equal(WallGeometryRejectedObservation.RetiredId, retired.Ignored);
        Assert.Contains("retired", retired.IgnoredDetail);
    }

    [Fact]
    public void AStored17FromBeforeTheRetirement_IsReadAsIgnored()
    {
        var photo = Photos((1, [3, 17])).Single();

        var markers = CaptureComputeDocuments.ParseMarkers(photo.MarkersJson);

        Assert.Equal(WallGeometryRejectedObservation.RetiredId, markers.Single(m => m.Id == 17).Ignored);
        Assert.Null(markers.Single(m => m.Id == 3).Ignored);
        Assert.Equal([3], CaptureComputeDocuments.UsableMarkers(PlanWith17, photo.MarkersJson).Select(m => m.Id));
    }

    [Fact]
    public void TheLeftOutDetections_AreListedInTheSolverNotes()
    {
        var record = new WallGeometryRejectedObservation
        {
            Id = 17, Photo = "p01", Reason = WallGeometryRejectedObservation.RetiredId,
        };
        Assert.StartsWith("Ignored marker 17 in IMG_1.HEIC: id 17 is retired", IgnoredDetectionFindings.Describe(record, "IMG_1.HEIC"));
    }

    private static List<WallCapturePhoto> Photos(params (int Index, int[] Ids)[] specs) => specs
        .Select(s => new WallCapturePhoto
        {
            Index = s.Index,
            StoredPath = $"p{s.Index}.jpg",
            ContentHash = $"h{s.Index}",
            Width = 4032,
            Height = 3024,
            Focal35mm = 24,
            CameraGroup = "cam",
            MarkersJson = JsonSerializer.Serialize(s.Ids.Select(id =>
                new CaptureMarker(id, [[1.5, 2], [3, 2], [3, 4], [1, 4]], false, 50)).ToList()),
        })
        .ToList();
}
