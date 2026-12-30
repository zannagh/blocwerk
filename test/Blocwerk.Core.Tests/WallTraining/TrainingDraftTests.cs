// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.WallTraining;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Saving the editor's changes into a draft: who may, the edit stamp, and what is refused.</summary>
public sealed class TrainingDraftTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task ASave_AddsChangesAndDeletes_KeepingTheDetectorsFacts()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await DetectedAsync(s);
        var draft = (await s.Drafts().GetAsync(id))!;
        var (box, other) = (draft.Labels.Holds[0], draft.Labels.Holds[1]);

        var moved = TrainingLabelSamples.Hold(0.35, 0.45, box.Id, "red");
        var added = TrainingLabelSamples.Hold(0.8, 0.8);
        var result = await s.Drafts().SaveAsync(id, draft.Stamp, new TrainingDraftChanges([added], [moved], [other.Id]));

        Assert.Equal(new TrainingSaveResult(TrainingSaveOutcome.Saved, draft.Stamp + 1), result);
        var saved = (await s.Drafts().GetAsync(id))!;
        Assert.Equal([box.Id, added.Id], saved.Labels.Holds.Select(x => x.Id));
        var first = saved.Labels.Holds[0];
        Assert.Equal((0.35, 0.45, "red"), (first.X, first.Y, first.Color));
        Assert.Equal((box.Confidence, box.BoxWidth), (first.Confidence, first.BoxWidth));
        Assert.Equal(0, saved.Labels.Holds[1].Confidence);
    }

    [Fact]
    public async Task ASaveFromAnOlderPage_IsRefused_AndWritesNothing()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await DetectedAsync(s);
        var stamp = (await s.Drafts().GetAsync(id))!.Stamp;
        await s.Drafts().SaveAsync(id, stamp, new TrainingDraftChanges([TrainingLabelSamples.Hold(0.1, 0.1)], [], []));

        var late = await s.Drafts().SaveAsync(id, stamp, new TrainingDraftChanges([TrainingLabelSamples.Hold(0.2, 0.2)], [], []));

        Assert.Equal(new TrainingSaveResult(TrainingSaveOutcome.Stale, stamp), late);

        // The page left behind saves again with what it was given: still refused, the other page's labels stay.
        var again = await s.Drafts().SaveAsync(id, late.Stamp, new TrainingDraftChanges([TrainingLabelSamples.Hold(0.3, 0.3)], [], []));
        Assert.Equal(TrainingSaveOutcome.Stale, again.Outcome);
        Assert.Equal(3, (await s.Drafts().GetAsync(id))!.Labels.Holds.Count);
    }

    [Fact]
    public async Task NameControlPointsAndKickboard_SurviveASave()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await DetectedAsync(s);
        var draft = (await s.Drafts().GetAsync(id))!;
        var hold = TrainingHoldMapper.ToHold(draft.Labels.Holds[0], id);
        hold.Name = "Crimp";
        hold.ShapeControlPoints = TrainingLabelSamples.Square(0.02);
        hold.IsOnKickboard = true;

        await s.Drafts().SaveAsync(id, draft.Stamp, new TrainingDraftChanges([], [hold], []));

        var back = TrainingHoldMapper.ToHold((await s.Drafts().GetAsync(id))!.Labels.Holds[0], id);
        Assert.Equal("Crimp", back.Name);
        Assert.Equal(4, back.ShapeControlPoints!.Count);
        Assert.True(back.IsOnKickboard);
    }

    [Fact]
    public async Task AHoldSaidToBeRight_CountsAsChecked_AlsoAfterALaterSave_AndCanBeTakenBack()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await DetectedAsync(s);
        var draft = (await s.Drafts().GetAsync(id))!;
        var hold = draft.Labels.Holds[0];
        Assert.Contains(hold.Id, draft.Unchecked!);

        var said = await s.Drafts().SayRightAsync(id, draft.Stamp, hold.Id, right: true);
        Assert.Equal(new TrainingSaveResult(TrainingSaveOutcome.Saved, draft.Stamp + 1), said);
        Assert.DoesNotContain(hold.Id, (await s.Drafts().GetAsync(id))!.Unchecked!);

        // The editor saves the same hold: what was said about it stays.
        var saved = await s.Drafts().SaveAsync(id, said.Stamp, new TrainingDraftChanges([], [TrainingHoldMapper.ToHold(hold, id)], []));
        var after = (await s.Drafts().GetAsync(id))!;
        Assert.True(after.Labels.Holds[0].Vouched);
        Assert.DoesNotContain(hold.Id, after.Unchecked!);

        await s.Drafts().SayRightAsync(id, saved.Stamp, hold.Id, right: false);
        Assert.Contains(hold.Id, (await s.Drafts().GetAsync(id))!.Unchecked!);
    }

    [Fact]
    public async Task AHoldTakenBack_StaysUnchecked_WhenItIsOnlySavedAgain_AndCountsOnceItsLabelIsChanged()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await DetectedAsync(s);
        var draft = (await s.Drafts().GetAsync(id))!;
        var hold = TrainingHoldMapper.ToHold(draft.Labels.Holds[0], id);
        var stamp = (await s.Drafts().SayRightAsync(id, draft.Stamp, hold.Id, right: false)).Stamp;

        hold.Name = "Crimp";
        stamp = (await s.Drafts().SaveAsync(id, stamp, new TrainingDraftChanges([], [hold], []))).Stamp;
        var renamed = (await s.Drafts().GetAsync(id))!;
        Assert.Equal(("Crimp", false), (renamed.Labels.Holds[0].Name, renamed.Labels.Holds[0].Vouched));
        Assert.Contains(hold.Id, renamed.Unchecked!);

        hold.X += 0.05;
        await s.Drafts().SaveAsync(id, stamp, new TrainingDraftChanges([], [hold], []));
        Assert.DoesNotContain(hold.Id, (await s.Drafts().GetAsync(id))!.Unchecked!);
    }

    [Fact]
    public async Task SayingRight_IsRefused_FromAnOlderPage_ForAHoldThatIsGone_AndForSomebodyElse()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await DetectedAsync(s);
        var draft = (await s.Drafts().GetAsync(id))!;
        var hold = draft.Labels.Holds[0].Id;

        Assert.Equal(TrainingSaveOutcome.Stale, (await s.Drafts().SayRightAsync(id, draft.Stamp - 1, hold, true)).Outcome);
        await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Drafts().SayRightAsync(id, draft.Stamp, Guid.NewGuid(), true));
        s.ActAs(s.Admin);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Drafts().SayRightAsync(id, draft.Stamp, hold, true));
        s.ActAs(s.Trainer);
        Assert.Equal(draft.Stamp, (await s.Drafts().GetAsync(id))!.Stamp);
    }

    [Fact]
    public async Task OnlyTheSwitchedOnOwner_MaySave()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await DetectedAsync(s);
        var stamp = (await s.Drafts().GetAsync(id))!.Stamp;
        var change = new TrainingDraftChanges([TrainingLabelSamples.Hold(0.1, 0.1)], [], []);

        s.ActAs(s.Admin);
        Assert.Null(await s.Drafts().GetAsync(id));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Drafts().SaveAsync(id, stamp, change));
        await s.Access().SetEnabledAsync(s.Admin.Id, true);
        Assert.Equal(TrainingSaveOutcome.NotFound, (await s.Drafts().SaveAsync(id, stamp, change)).Outcome);

        s.ActAs(s.Stranger);
        Assert.Null(await s.Drafts().GetAsync(id));

        s.ActAs(s.Trainer);
        await Assert.ThrowsAnyAsync<Exception>(() => s.Drafts(gate: s.Gate(TrainingScenario.Kiosk(h.WallId))).SaveAsync(id, stamp, change));
        await Assert.ThrowsAnyAsync<Exception>(() => s.Drafts(gate: s.Gate(apiKey: TrainingScenario.ApiKey())).GetAsync(id));

        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(s.Trainer.Id, false);
        s.ActAs(s.Trainer);
        Assert.False((await s.Drafts().GetAsync(id))!.Editable);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Drafts().SaveAsync(id, stamp, change));
    }

    [Fact]
    public async Task BrokenShapes_AreRefused()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await DetectedAsync(s);
        var stamp = (await s.Drafts().GetAsync(id))!.Stamp;
        var broken = TrainingLabelSamples.Hold(double.NaN, 0.5);
        var tooMany = TrainingLabelSamples.Hold(0.5, 0.5);
        tooMany.ShapePoints = [.. Enumerable.Range(0, TrainingDraftEdit.MaxPoints + 1).Select(i => new ShapePoint { Dx = i * 1e-4, Dy = 0 })];

        await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Drafts().SaveAsync(id, stamp, new TrainingDraftChanges([broken], [], [])));
        await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Drafts().SaveAsync(id, stamp, new TrainingDraftChanges([tooMany], [], [])));
        Assert.Equal(stamp, (await s.Drafts().GetAsync(id))!.Stamp);
    }

    [Fact]
    public async Task WhileTheDetectorRuns_NothingCanBeSaved()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());

        var result = await s.Drafts().SaveAsync(id, 0, new TrainingDraftChanges([TrainingLabelSamples.Hold(0.1, 0.1)], [], []));

        Assert.Equal(TrainingSaveOutcome.NotFound, result.Outcome);
    }

    [Fact]
    public async Task DetectingAndLabelling_LeaveNoTraceOnAnyWall()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var before = await CountsAsync();

        var id = await DetectedAsync(s);
        var draft = (await s.Drafts().GetAsync(id))!;

        // The holds the editor works on, as the page makes them: they carry the project id where a wall id goes.
        var shown = draft.Labels.Holds.Select(x => TrainingHoldMapper.ToHold(x, id)).ToList();
        shown[1].X += 0.01;
        var saved = await s.Drafts().SaveAsync(
            id, draft.Stamp, new TrainingDraftChanges([TrainingLabelSamples.Hold(0.1, 0.1)], [shown[1]], [shown[0].Id]));

        Assert.Equal(TrainingSaveOutcome.Saved, saved.Outcome);
        Assert.All(shown, x => Assert.Equal(id, x.WallId));
        Assert.Equal(before, await CountsAsync());
    }

    private static async Task<Guid> DetectedAsync(TrainingScenario s)
    {
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var detector = Substitute.For<IHoldDetectionService>();
        detector.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>())
            .Returns([new DetectedHold(0.3, 0.4, 0.05, null, 0.9, 0.1, 0.08), new DetectedHold(0.45, 0.5, 0.04, null, 0.8), new DetectedHold(0.75, 0.5, 0.1, "white", 0.7)]);
        await s.Runner(detector).RunAsync(id, CancellationToken.None);
        return id;
    }

    private async Task<(int, int, int, int, int, int)> CountsAsync()
    {
        await using var db = h.CreateContext();
        return (
            await db.Walls.CountAsync(),
            await db.Holds.CountAsync(),
            await db.ActivityLog.CountAsync(),
            await db.WallChanges.CountAsync(),
            await db.ChangeJournalEntries.CountAsync(),
            await db.GpuJobs.CountAsync());
    }
}
