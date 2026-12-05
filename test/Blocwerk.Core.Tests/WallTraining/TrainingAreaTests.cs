// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.WallTraining;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Volumes, ignored and checked areas: what is saved, what is refused, and when a check no longer counts.</summary>
public sealed class TrainingAreaTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task Areas_AreSaved_InsideThePhoto()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await DetectedAsync(s);
        var stamp = (await s.Drafts().GetAsync(id))!.Stamp;
        var ignore = new TrainingArea { Id = Guid.NewGuid(), Kind = TrainingAreaKind.Ignore, Reason = TrainingIgnoreReason.Person, Points = TrainingArea.Box(-0.2, 0.1, 0.3, 0.4) };
        var check = new TrainingArea { Id = Guid.NewGuid(), Kind = TrainingAreaKind.Checked, Reason = TrainingIgnoreReason.Mat, Points = TrainingArea.Box(0.5, 0.5, 0.9, 0.9) };

        var result = await s.Drafts().SaveAreasAsync(id, stamp, [ignore, check], wholeImageChecked: true);

        Assert.Equal(TrainingSaveOutcome.Saved, result.Outcome);
        var labels = (await s.Drafts().GetAsync(id))!.Labels;
        Assert.True(labels.WholeImageChecked);
        Assert.Equal(0, labels.Areas.Single(a => a.Id == ignore.Id).Points.Min(p => p.X));
        Assert.Null(labels.Areas.Single(a => a.Id == check.Id).Reason);
    }

    [Fact]
    public async Task AnIgnoredAreaWithoutAReason_OrWithoutAShape_IsRefused()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await DetectedAsync(s);
        var stamp = (await s.Drafts().GetAsync(id))!.Stamp;
        var noReason = new TrainingArea { Id = Guid.NewGuid(), Kind = TrainingAreaKind.Ignore, Points = TrainingArea.Box(0.1, 0.1, 0.2, 0.2) };
        var line = new TrainingArea { Id = Guid.NewGuid(), Kind = TrainingAreaKind.Checked, Points = [new(0.1, 0.1), new(0.2, 0.2)] };

        await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Drafts().SaveAreasAsync(id, stamp, [noReason], false));
        await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Drafts().SaveAreasAsync(id, stamp, [line], false));
        Assert.Equal(TrainingSaveOutcome.Stale, (await s.Drafts().SaveAreasAsync(id, stamp - 1, [], false)).Outcome);
    }

    [Fact]
    public async Task AHoldEditInACheckedArea_ClearsThatCheck_AndTheWholeImageCheck()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await DetectedAsync(s);
        var draft = (await s.Drafts().GetAsync(id))!;
        var around = new TrainingArea { Id = Guid.NewGuid(), Kind = TrainingAreaKind.Checked, Points = TrainingArea.Box(0.2, 0.3, 0.4, 0.5) };
        var elsewhere = new TrainingArea { Id = Guid.NewGuid(), Kind = TrainingAreaKind.Checked, Points = TrainingArea.Box(0.8, 0.8, 0.9, 0.9) };
        var saved = await s.Drafts().SaveAreasAsync(id, draft.Stamp, [around, elsewhere], wholeImageChecked: true);

        var moved = TrainingHoldMapper.ToHold(draft.Labels.Holds[0], id);
        moved.X += 0.01;
        await s.Drafts().SaveAsync(id, saved.Stamp, new TrainingDraftChanges([], [moved], []));

        var labels = (await s.Drafts().GetAsync(id))!.Labels;
        Assert.False(labels.WholeImageChecked);
        Assert.True(labels.Areas.Single(a => a.Id == around.Id).NeedsCheck);
        Assert.False(labels.Areas.Single(a => a.Id == elsewhere.Id).NeedsCheck);
    }

    [Fact]
    public async Task ADetectedVolumeWithAFineOutline_StartsAsAnAreaThatCanBeSaved()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var detector = Substitute.For<IHoldDetectionService>();
        detector.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>()).Returns([new DetectedHold(0.5, 0.5, 0.1, "white", 0.8)]);
        var outliner = Substitute.For<IHoldOutlineBatch>();
        outliner.OutlineAsync(Arg.Any<byte[]>(), Arg.Any<IReadOnlyList<HoldSeed>>(), Arg.Any<HoldOutlineBatchOptions>(), Arg.Any<CancellationToken>())
            .Returns(new HoldOutlineBatchResult(1200, 900, [TrainingLabelSamples.RoundOutline(0.5, 0.5, 0.08, 96)]));
        await s.Runner(detector, outliner).RunAsync(id, CancellationToken.None);

        var draft = (await s.Drafts().GetAsync(id))!;
        var volume = Assert.Single(draft.Labels.Areas);
        Assert.InRange(volume.Points.Count, 3, TrainingAreaRules.MaxPoints);
        Assert.Equal(TrainingSaveOutcome.Saved, (await s.Drafts().SaveAreasAsync(id, draft.Stamp, draft.Labels.Areas, false)).Outcome);
    }

    [Fact]
    public async Task ABoxWithoutArea_IsRefused()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await DetectedAsync(s);
        var stamp = (await s.Drafts().GetAsync(id))!.Stamp;
        var flat = new TrainingArea { Id = Guid.NewGuid(), Kind = TrainingAreaKind.Checked, Points = TrainingArea.Box(0.1, 0.1, 0.6, 0.1) };

        await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Drafts().SaveAreasAsync(id, stamp, [flat], false));
    }

    [Fact]
    public async Task AHoldWhoseOutlineReachesIntoACheckedArea_ClearsThatCheck()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await DetectedAsync(s);
        var draft = (await s.Drafts().GetAsync(id))!;

        // The hold's centre (0.3, 0.4) is outside the area; its outline (radius 0.05) reaches into it.
        var edge = new TrainingArea { Id = Guid.NewGuid(), Kind = TrainingAreaKind.Checked, Points = TrainingArea.Box(0.33, 0.3, 0.6, 0.5) };
        var saved = await s.Drafts().SaveAreasAsync(id, draft.Stamp, [edge], false);
        var moved = TrainingHoldMapper.ToHold(draft.Labels.Holds[0], id);
        moved.Color = "red";
        await s.Drafts().SaveAsync(id, saved.Stamp, new TrainingDraftChanges([], [moved], []));

        Assert.True((await s.Drafts().GetAsync(id))!.Labels.Areas.Single().NeedsCheck);
    }

    [Fact]
    public async Task ALongThinHoldLyingAcrossACheckedArea_ClearsThatCheck()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await DetectedAsync(s);
        var draft = (await s.Drafts().GetAsync(id))!;
        var area = new TrainingArea { Id = Guid.NewGuid(), Kind = TrainingAreaKind.Checked, Points = TrainingArea.Box(0.45, 0.6, 0.55, 0.8) };
        var saved = await s.Drafts().SaveAreasAsync(id, draft.Stamp, [area], false);

        // A rail from x 0.3 to 0.7 at y 0.7: none of its corners is in the area, none of the area's in it; edges cross.
        var rail = TrainingLabelSamples.Hold(0.5, 0.7);
        rail.ShapePoints = [new() { Dx = -0.2, Dy = -0.01 }, new() { Dx = 0.2, Dy = -0.01 }, new() { Dx = 0.2, Dy = 0.01 }, new() { Dx = -0.2, Dy = 0.01 }];
        rail.X = 0.5;
        await s.Drafts().SaveAsync(id, saved.Stamp, new TrainingDraftChanges([rail], [], []));

        Assert.True((await s.Drafts().GetAsync(id))!.Labels.Areas.Single().NeedsCheck);
    }

    private static async Task<Guid> DetectedAsync(TrainingScenario s)
    {
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var detector = Substitute.For<IHoldDetectionService>();
        detector.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>())
            .Returns([new DetectedHold(0.3, 0.4, 0.05, null, 0.9)]);
        await s.Runner(detector).RunAsync(id, CancellationToken.None);
        return id;
    }
}
