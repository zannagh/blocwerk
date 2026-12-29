// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Controllers.WallTraining;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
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
    public void TheStore_KeepsOneProjectAUser_AndTheNewestSteps()
    {
        var (user, project, other) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var labels = new TrainingLabels();
        var batches = Enumerable.Range(0, TrainingMergeSplitUndo.MaxSteps + 1).Select(_ => Guid.NewGuid()).ToList();
        foreach (var batch in batches)
        {
            undo.Add(user, project, batch, 1, labels);
        }

        Assert.Null(undo.Take(user, project, batches[0]));
        Assert.NotNull(undo.Take(user, project, batches[1]));
        Assert.Null(undo.Take(user, other, batches[2]));

        undo.Add(user, other, Guid.NewGuid(), 1, labels);
        Assert.Null(undo.Take(user, project, batches[2]));
    }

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
            undo,
            NullLogger<MeWallTrainingHoldToolsController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() },
            },
        };
}
