// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>The editor's merge and split tools on a training draft: shapes, where each hold came from, undo.</summary>
public sealed class TrainingMergeSplitTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task Merging_JoinsTheOutlines_AndRemembersBothProposals()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (id, first, second, _) = await ProjectAsync(s);
        var tools = Tools(s);

        var preview = await tools.PreviewMergeAsync(id, first, second);
        await tools.MergeAsync(id, first, second);

        var holds = (await s.Drafts().GetAsync(id))!.Labels.Holds;
        Assert.DoesNotContain(holds, x => x.Id == second);
        var merged = holds.Single(x => x.Id == first);
        Assert.Equal(new[] { first, second }.Order(), merged.Origins!.Order());
        Assert.NotEmpty(preview.Outline.Outer);
    }

    [Fact]
    public async Task AnArrow_ComesAlongInAMerge_AndStaysOnBothPartsOfASplit()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (id, first, second, far) = await ProjectAsync(s);
        var draft = (await s.Drafts().GetAsync(id))!;
        var (other, alone) = (Aimed(draft, second, id), Aimed(draft, far, id));
        await s.Drafts().SaveAsync(id, draft.Stamp, new TrainingDraftChanges([], [other, alone], []));

        await Tools(s).MergeAsync(id, first, second);
        await Tools(s).SplitAsync(id, far, [new(0.8, 0.3), new(0.8, 0.7)], []);

        var holds = (await s.Drafts().GetAsync(id))!.Labels.Holds;
        Assert.Equal(3, holds.Count);
        Assert.All(holds, x => Assert.Equal((0d, 0.1), (x.Pull!.Dx, x.Pull.Dy)));
    }

    [Fact]
    public async Task HoldsFarApart_AreNotMerged()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (id, first, _, far) = await ProjectAsync(s);

        await Assert.ThrowsAsync<UserFacingException>(() => Tools(s).MergeAsync(id, first, far));
    }

    [Fact]
    public async Task Splitting_MakesTwoHolds_BothFromTheOneProposal()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (id, _, _, far) = await ProjectAsync(s);
        NormalizedPoint[] stroke = [new(0.8, 0.3), new(0.8, 0.7)];

        var preview = await Tools(s).PreviewSplitAsync(id, far, stroke);
        var result = await Tools(s).SplitAsync(id, far, stroke, []);

        Assert.Null(preview.Refusal);
        var holds = (await s.Drafts().GetAsync(id))!.Labels.Holds;
        Assert.Equal([far], holds.Single(x => x.Id == far).Origins);
        Assert.Equal([far], holds.Single(x => x.Id == result.OtherHoldId).Origins);
    }

    [Fact]
    public async Task Undo_RestoresTheDraft_UnlessItWasSavedSince()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (id, first, second, _) = await ProjectAsync(s);
        var tools = Tools(s);
        var before = (await s.Drafts().GetAsync(id))!.Labels.Holds.Count;

        var merge = await tools.MergeAsync(id, first, second);
        Assert.True((await tools.UndoAsync(id, merge.BatchId)).Reverted);
        Assert.Equal(before, (await s.Drafts().GetAsync(id))!.Labels.Holds.Count);

        var again = await tools.MergeAsync(id, first, second);
        var stamp = (await s.Drafts().GetAsync(id))!.Stamp;
        await s.Drafts().SaveAsync(id, stamp, new TrainingDraftChanges([TrainingLabelSamples.Hold(0.1, 0.1)], [], []));
        Assert.False((await tools.UndoAsync(id, again.BatchId)).Reverted);
    }

    [Fact]
    public async Task AMergeFromAPageLeftBehind_IsRefused()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (id, first, second, _) = await ProjectAsync(s);
        var tools = Tools(s);
        tools.PageStamp = (await s.Drafts().GetAsync(id))!.Stamp;
        await s.Drafts().SaveAsync(id, tools.PageStamp.Value, new TrainingDraftChanges([TrainingLabelSamples.Hold(0.1, 0.1)], [], []));

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => tools.MergeAsync(id, first, second));

        Assert.Equal(TrainingMergeSplitService.StaleMessage, refused.Message);
        Assert.Equal(4, (await s.Drafts().GetAsync(id))!.Labels.Holds.Count);
    }

    [Fact]
    public async Task AHandAddedHold_BringsNoOriginToAMerge_AndUndoGoesOnceSavedSince()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (id, first, _, _) = await ProjectAsync(s);
        var draft = (await s.Drafts().GetAsync(id))!;
        var added = TrainingLabelSamples.Hold(0.31, 0.42);
        var saved = await s.Drafts().SaveAsync(id, draft.Stamp, new TrainingDraftChanges([added], [], []));
        var tools = Tools(s);
        tools.PageStamp = saved.Stamp;

        var merge = await tools.MergeAsync(id, first, added.Id);

        Assert.Equal([first], (await s.Drafts().GetAsync(id))!.Labels.Holds.Single(x => x.Id == first).Origins);
        var after = await s.Drafts().SaveAsync(id, tools.PageStamp.Value, new TrainingDraftChanges([TrainingLabelSamples.Hold(0.9, 0.1)], [], []));
        tools.PageStamp = after.Stamp;
        Assert.False((await tools.UndoAsync(id, merge.BatchId)).Reverted);
    }

    [Fact]
    public async Task AnotherUsersProject_CannotBeMerged()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (id, first, second, _) = await ProjectAsync(s);

        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(s.Admin.Id, true);
        await Assert.ThrowsAsync<UserFacingException>(() => Tools(s).MergeAsync(id, first, second));
        await using var db = h.CreateContext();
        Assert.Equal(3, TrainingLabels.Parse((await db.TrainingProjects.SingleAsync(p => p.Id == id)).DraftJson).Holds.Count);
    }

    private static Hold Aimed(TrainingDraft draft, Guid holdId, Guid projectId)
    {
        var hold = TrainingHoldMapper.ToHold(draft.Labels.Holds.Single(x => x.Id == holdId), projectId);
        hold.SetPull(new ShapePoint { Dx = 0, Dy = 0.1 });
        return hold;
    }

    private static TrainingMergeSplitService Tools(TrainingScenario s) =>
        new(new TrainingDraftWriter(s.Harness.DbContextFactory, s.Gate()));

    // Two overlapping round holds, and a third far away.
    private static async Task<(Guid Id, Guid First, Guid Second, Guid Far)> ProjectAsync(TrainingScenario s)
    {
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var detector = Substitute.For<IHoldDetectionService>();
        detector.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>())
            .Returns([new DetectedHold(0.3, 0.4, 0.04, null, 0.9), new DetectedHold(0.34, 0.4, 0.04, null, 0.9), new DetectedHold(0.8, 0.5, 0.06, null, 0.9)]);
        await s.Runner(detector).RunAsync(id, CancellationToken.None);
        var holds = (await s.Drafts().GetAsync(id))!.Labels.Holds;
        return (id, holds[0].Id, holds[1].Id, holds[2].Id);
    }
}
