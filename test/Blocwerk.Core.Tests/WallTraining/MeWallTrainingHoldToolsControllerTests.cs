// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Controllers.WallTraining;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary><c>…/projects/{id}/holds</c>: merge, split and undo on a training photo from the app.</summary>
public sealed class MeWallTrainingHoldToolsControllerTests : IDisposable
{
    private readonly WallTestHarness h = new();
    private readonly MutableTestClock clock = new(new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero));
    private readonly TrainingMergeSplitUndo undo;

    public MeWallTrainingHoldToolsControllerTests() => undo = new TrainingMergeSplitUndo(clock);

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task AMerge_SavesTheDraft_AnswersTheNewStamp_AndCanBeUndone()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (id, first, second) = await ProjectAsync(s);
        var stamp = await s.StampAsync(id);

        var preview = Answer<HoldMergePreview>(await Controller(s).PreviewMerge(id, new(first, second, null), default));
        var merged = Answer<DeviceTrainingToolResult>(await Controller(s).Merge(id, new(first, second, stamp), default));

        Assert.NotEmpty(preview.Outline.Outer);
        Assert.Equal(await s.StampAsync(id), merged.Stamp);
        Assert.Single((await s.Drafts().GetAsync(id))!.Labels.Holds);

        // Another request, another service: the step is still there.
        var undone = Answer<DeviceTrainingUndone>(await Controller(s).Undo(id, merged.BatchId, default));
        Assert.True(undone.Reverted);
        Assert.Equal(await s.StampAsync(id), undone.Stamp);
        Assert.Equal(2, (await s.Drafts().GetAsync(id))!.Labels.Holds.Count);
    }

    [Fact]
    public async Task AMergeOrSplit_OnLabelsSavedMeanwhile_Is409_AndChangesNothing()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (id, first, second) = await ProjectAsync(s);
        var stale = await s.StampAsync(id);
        await s.Drafts().SaveAsync(id, stale, new TrainingDraftChanges([TrainingLabelSamples.Hold(0.1, 0.1)], [], []));
        NormalizedPoint[] stroke = [new(0.3, 0.3), new(0.3, 0.5)];

        var merge = Assert.IsType<ConflictObjectResult>(await Controller(s).Merge(id, new(first, second, stale), default));
        Assert.IsType<ConflictObjectResult>(await Controller(s).Split(id, first, new(stroke, stale), default));

        Assert.Equal(TrainingMergeSplitService.StaleMessage, Assert.IsType<ApiErrorResponse>(merge.Value).Message);
        Assert.Equal(3, (await s.Drafts().GetAsync(id))!.Labels.Holds.Count);
    }

    [Fact]
    public async Task AWriteWithoutItsStamp_Is400()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (id, first, second) = await ProjectAsync(s);

        Assert.IsType<BadRequestObjectResult>(await Controller(s).Merge(id, new(first, second, null), default));
    }

    [Fact]
    public async Task SomebodyElse_Gets404_AndCannotUseUpTheOwnersUndo()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (id, first, second) = await ProjectAsync(s);
        var merged = Answer<DeviceTrainingToolResult>(
            await Controller(s).Merge(id, new(first, second, await s.StampAsync(id)), default));

        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(s.Admin.Id, true);
        Assert.IsType<NotFoundResult>(await Controller(s).Undo(id, merged.BatchId, default));
        Assert.IsType<NotFoundResult>(await Controller(s).PreviewMerge(id, new(first, second, null), default));
        Assert.IsType<NotFoundResult>(await Controller(s).Merge(id, new(first, second, merged.Stamp), default));

        s.ActAs(s.Trainer);
        Assert.True(Answer<DeviceTrainingUndone>(await Controller(s).Undo(id, merged.BatchId, default)).Reverted);
    }

    [Fact]
    public async Task AfterItsLifetime_AStepIsGone()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (id, first, second) = await ProjectAsync(s);
        var merged = Answer<DeviceTrainingToolResult>(
            await Controller(s).Merge(id, new(first, second, await s.StampAsync(id)), default));

        clock.Advance(TrainingMergeSplitUndo.Lifetime + TimeSpan.FromSeconds(1));
        var undone = Answer<DeviceTrainingUndone>(await Controller(s).Undo(id, merged.BatchId, default));

        Assert.False(undone.Reverted);
        Assert.Null(undone.Stamp);
        Assert.Single((await s.Drafts().GetAsync(id))!.Labels.Holds);
    }

    [Fact]
    public async Task ASplit_SavesTwoHolds_AndCanBeUndone()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (id, first, _) = await ProjectAsync(s);
        var hold = (await s.Drafts().GetAsync(id))!.Labels.Holds.Single(x => x.Id == first);

        var split = Answer<DeviceTrainingToolResult>(
            await Controller(s).Split(id, first, new(Across(hold), await s.StampAsync(id)), default));

        Assert.Equal(3, (await s.Drafts().GetAsync(id))!.Labels.Holds.Count);
        Assert.True(Answer<DeviceTrainingUndone>(await Controller(s).Undo(id, split.BatchId, default)).Reverted);
        Assert.Equal(2, (await s.Drafts().GetAsync(id))!.Labels.Holds.Count);
    }

    [Fact]
    public async Task ATooLongStroke_Is400()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (id, first, _) = await ProjectAsync(s);
        var stroke = Enumerable.Range(0, DeviceHoldSplitRequest.MaxStrokePoints + 1)
            .Select(i => new NormalizedPoint(0.3, i / 2000.0))
            .ToList();

        Assert.IsType<BadRequestObjectResult>(await Controller(s).PreviewSplit(id, first, new(stroke, null), default));
        Assert.IsType<BadRequestObjectResult>(await Controller(s).Split(id, first, new(stroke, 1), default));
    }

    [Fact]
    public async Task ASwitchedOffOwner_Gets403()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (id, first, second) = await ProjectAsync(s);
        var stamp = await s.StampAsync(id);
        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(s.Trainer.Id, false);
        s.ActAs(s.Trainer);

        var preview = Assert.IsType<ObjectResult>(await Controller(s).PreviewMerge(id, new(first, second, null), default));
        var merge = Assert.IsType<ObjectResult>(await Controller(s).Merge(id, new(first, second, stamp), default));

        Assert.Equal(StatusCodes.Status403Forbidden, preview.StatusCode);
        Assert.Equal(StatusCodes.Status403Forbidden, merge.StatusCode);
    }

    [Fact]
    public async Task AnOwnerWhoHasNotReadTheNotice_Gets403WithItsMessage()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (id, first, second) = await ProjectAsync(s);
        await using (var db = h.CreateContext())
        {
            await db.TrainingNoticeReads.ExecuteDeleteAsync();
        }

        var refused = Assert.IsType<ObjectResult>(await Controller(s).PreviewMerge(id, new(first, second, null), default));

        Assert.Equal(StatusCodes.Status403Forbidden, refused.StatusCode);
        Assert.Equal(TrainingGate.NoticeUnreadMessage, Assert.IsType<ApiErrorResponse>(refused.Value).Message);
    }

    [Fact]
    public async Task APhotoThatIsNoDraft_Is404()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());

        // Detection has not run: the labels cannot be changed yet.
        Assert.IsType<NotFoundResult>(
            await Controller(s).PreviewMerge(id, new(Guid.NewGuid(), Guid.NewGuid(), null), default));
    }

    [Fact]
    public async Task AfterASaveSince_TheStepNoLongerUndoes()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (id, first, second) = await ProjectAsync(s);
        var merged = Answer<DeviceTrainingToolResult>(
            await Controller(s).Merge(id, new(first, second, await s.StampAsync(id)), default));
        await s.Drafts().SaveAsync(id, merged.Stamp, new TrainingDraftChanges([TrainingLabelSamples.Hold(0.1, 0.1)], [], []));

        var undone = Answer<DeviceTrainingUndone>(await Controller(s).Undo(id, merged.BatchId, default));

        Assert.False(undone.Reverted);
        Assert.Equal(2, (await s.Drafts().GetAsync(id))!.Labels.Holds.Count);
    }

    [Fact]
    public void TheStore_KeepsTheNewestStepOfEachUser()
    {
        var (user, project) = (Guid.NewGuid(), Guid.NewGuid());
        var (older, newer) = (Guid.NewGuid(), Guid.NewGuid());
        undo.Add(user, project, older, 1, new TrainingLabels());
        undo.Add(user, project, newer, 2, new TrainingLabels());

        Assert.Null(undo.Take(user, project, older));
        Assert.Null(undo.Take(user, Guid.NewGuid(), newer));
        Assert.NotNull(undo.Take(user, project, newer));
    }

    [Fact]
    public void TheStore_LetsTheUserWhoChangedLongestAgoGo()
    {
        var project = Guid.NewGuid();
        var users = Enumerable.Range(0, TrainingMergeSplitUndo.MaxUsers + 1).Select(_ => (User: Guid.NewGuid(), Batch: Guid.NewGuid())).ToList();
        foreach (var (user, batch) in users)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            undo.Add(user, project, batch, 1, new TrainingLabels());
        }

        Assert.Equal(TrainingMergeSplitUndo.MaxUsers, undo.Count);
        Assert.Null(undo.Take(users[0].User, project, users[0].Batch));
        Assert.NotNull(undo.Take(users[1].User, project, users[1].Batch));
    }

    [Fact]
    public void TheStore_DropsExpiredStepsByItself()
    {
        var timers = new SweepTestClock();
        using var store = new TrainingMergeSplitUndo(timers);
        store.Add(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, new TrainingLabels());

        timers.Now += TrainingMergeSplitUndo.Lifetime + TimeSpan.FromSeconds(1);
        timers.Sweep!();

        Assert.Equal(0, store.Count);
    }

    [Fact]
    public void ThePagesSteps_DoNotExpire_AndKeepEveryOne()
    {
        var steps = new TrainingPageUndoSteps();
        var project = Guid.NewGuid();
        var (older, newer) = (Guid.NewGuid(), Guid.NewGuid());
        steps.Add(Guid.Empty, project, older, 1, new TrainingLabels());
        steps.Add(Guid.Empty, project, newer, 2, new TrainingLabels());

        Assert.NotNull(steps.Take(Guid.Empty, project, newer));
        Assert.NotNull(steps.Take(Guid.Empty, project, older));
    }

    // A line from left of the hold to right of it.
    private static NormalizedPoint[] Across(TrainingHold hold) =>
        [new(hold.X - 0.2, hold.Y), new(hold.X + 0.2, hold.Y)];

    private static T Answer<T>(IActionResult result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result).Value);

    // Two overlapping round holds.
    private static async Task<(Guid Id, Guid First, Guid Second)> ProjectAsync(TrainingScenario s)
    {
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var detector = Substitute.For<IHoldDetectionService>();
        detector.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>())
            .Returns([new DetectedHold(0.3, 0.4, 0.04, null, 0.9), new DetectedHold(0.34, 0.4, 0.04, null, 0.9)]);
        await s.Runner(detector).RunAsync(id, CancellationToken.None);
        var holds = (await s.Drafts().GetAsync(id))!.Labels.Holds;
        return (id, holds[0].Id, holds[1].Id);
    }

    private MeWallTrainingHoldToolsController Controller(TrainingScenario s) =>
        new(
            s.Drafts(),
            new TrainingDraftWriter(s.Harness.DbContextFactory, s.Gate()),
            s.Access(),
            undo,
            NullLogger<MeWallTrainingHoldToolsController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() },
            },
        };
}
