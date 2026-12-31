// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Projects ready to confirm, and the bundle service.</summary>
internal sealed partial class TrainingScenario
{
    public TrainingConfirmLimit Confirms { get; } = new();

    public TrainingBundleService Bundles(TrainingGate? gate = null) =>
        new(Harness.DbContextFactory, gate ?? Gate(), new TrainingQuota(Settings), Store, Slots, Confirms, NullLogger<TrainingBundleService>.Instance);

    /// <summary>An uploaded photo with two detected holds; no source stated, nothing checked.</summary>
    public async Task<Guid> DetectedAsync(int seed = 1)
    {
        var id = await Projects().CreateAsync(DrawnPhoto.Jpeg(seed));
        var detector = Substitute.For<IHoldDetectionService>();
        detector.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>())
            .Returns([new DetectedHold(0.3, 0.4, 0.05, null, 0.9), new DetectedHold(0.6, 0.3, 0.04, null, 0.8)]);
        await Runner(detector).RunAsync(id, CancellationToken.None);
        return id;
    }

    /// <summary>A detected photo with its source stated and the whole image checked: ready to confirm.</summary>
    public async Task<Guid> ReadyAsync(int seed = 1)
    {
        var id = await DetectedAsync(seed);
        await Projects().SaveRightsAsync(id, new TrainingRights(TrainingSource.OwnPhoto, null, null, null, null, true));
        await Drafts().SaveAreasAsync(id, await StampAsync(id), [], wholeImageChecked: true);
        return id;
    }

    public async Task<int> StampAsync(Guid id) => (await Drafts().GetAsync(id))!.Stamp;
}
