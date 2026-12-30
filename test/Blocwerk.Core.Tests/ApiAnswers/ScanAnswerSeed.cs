// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Services.ScanView;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>Scan answers with every list filled and every nullable object set, so that each nested type is checked.</summary>
internal static class ScanAnswerSeed
{
    public static WallScanSummary Summary(Guid scanId) => new(
        scanId,
        DateTimeOffset.UtcNow,
        DateTimeOffset.UtcNow,
        "Imported",
        "iPhone",
        1000,
        true,
        WallCaptureStatus.Imported,
        DateTimeOffset.UtcNow,
        true,
        DateTimeOffset.UtcNow,
        true,
        new ScanPlacementReport("holds", 4.5, "good", ["warning"], ["tip"], new ScanSizeVsModel(1.01, [1000, 1010], [2000, 2020])));

    public static ScanUploadState Upload(Guid wallId, Guid scanId) =>
        new(scanId, wallId, ScanUploadState.Uploading, "Uploading", ["photo.jpg"], 2, 1000, 500);

    public static ScanRunnerAvailability Runner() => ScanRunnerAvailability.None(ScanRunnerNoneReason.NoRunner, DateTimeOffset.UtcNow);

    public static ScanProcessInfo Process(Guid scanId) => new(
        scanId,
        [new ScanPanelPhoto("photo.jpg", 0, 0)],
        true,
        true,
        "Another update is open.",
        Guid.NewGuid(),
        Runner(),
        "Only a wall admin can confirm it.");

    public static ScanViewDocument View(Guid wallId)
    {
        var sha = new string('a', 64);
        var face = new ScanViewFace("f1", 1.5, [[0, 0], [1, 0], [1, 1]]) { Normal = [0, 0, 1] };
        var camera = new ScanViewCamera(1000, 500, 500, 0.1, 0.01, [1, 0, 0, 0, 1, 0, 0, 0, 1], [0, 0, 1], [face]);
        var levels = new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["0"] = new Dictionary<string, string> { ["0_0"] = sha },
        };
        var panel = new ScanViewPanel(Guid.NewGuid(), sha, 2000, 1500, 512, [1, 2], levels, camera, [0, 0, 1, 1]);
        var mesh = new ScanViewMesh(sha, 8, 8, [new ScanViewChunk(sha, 2, [0, 0, 0], [1, 1, 1])]);
        return new ScanViewDocument(1, wallId, [panel], mesh);
    }
}
