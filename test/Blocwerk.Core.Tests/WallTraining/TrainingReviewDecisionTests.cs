// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining.Bundles;
using Blocwerk.Web.Components.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Deciding from the waiting list: several at once, undo, a reason, and never a version that changed.</summary>
public sealed class TrainingReviewDecisionTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task SeveralApprovedTogether_AreRecordedPerVersion_AndCanBeUndone()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var ids = new[] { await ConfirmedAsync(s, 1), await ConfirmedAsync(s, 2) };
        s.ActAs(s.Admin);

        var decision = await Review(s).DecideWaitingAsync(ids, approve: true);

        Assert.Equal((2, 0), (decision.BundleIds.Count, decision.Skipped));
        await using (var db = h.CreateContext())
        {
            Assert.All(await db.TrainingBundles.ToListAsync(), b => Assert.Equal((s.Admin.Id, true), (b.ApprovedByUserId!.Value, b.ApprovedAt != null)));
        }

        Assert.Equal(2, await Review(s).UndoAsync(decision));
        Assert.Equal(new TrainingReviewCounts(2, 0, 0, 0), await Review(s).CountsAsync());
        await using var after = h.CreateContext();
        Assert.All(await after.TrainingBundles.ToListAsync(), b => Assert.Null(b.ApprovedByUserId));
    }

    [Fact]
    public async Task AVersionDecidedMeanwhile_IsLeftAlone_AndAnUndoDoesNotTakeItBack()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var bundleId = await ConfirmedAsync(s);
        s.ActAs(s.Admin);
        var first = await Review(s).DecideWaitingAsync([bundleId], approve: true);
        Assert.True(await Review(s).RejectAsync(bundleId, TrainingRejectReason.Blurred));

        var again = await Review(s).DecideWaitingAsync([bundleId], approve: true);

        Assert.Equal((0, 1), (again.BundleIds.Count, again.Skipped));
        Assert.Equal(0, await Review(s).UndoAsync(first));
        Assert.Equal(new TrainingReviewCounts(0, 0, 1, 0), await Review(s).CountsAsync());
    }

    [Fact]
    public async Task AReplacedVersion_IsNotApprovedByAccident()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var first = await ConfirmedAsync(s);
        s.ActAs(s.Admin);
        var shown = Assert.Single(await Review(s).ListAsync());

        s.ActAs(s.Trainer);
        var project = await ProjectOfAsync(first);
        await s.Bundles().EditAgainAsync(project);
        await s.Bundles().ConfirmAsync(project, await s.StampAsync(project));

        s.ActAs(s.Admin);
        var decision = await Review(s).DecideWaitingAsync([shown.BundleId], approve: true);

        Assert.Equal((0, 1), (decision.BundleIds.Count, decision.Skipped));
        Assert.Equal(2, Assert.Single(await Review(s).ListAsync()).Version);
        Assert.Equal(new TrainingReviewCounts(1, 0, 0, 0), await Review(s).CountsAsync());
    }

    [Fact]
    public async Task TheReason_ReachesTheOwner_AndGoesWithUndoApprovalAndWithdrawal()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var bundleId = await ConfirmedAsync(s);
        var project = await ProjectOfAsync(bundleId);
        s.ActAs(s.Admin);
        var no = await Review(s).DecideWaitingAsync([bundleId], approve: false, TrainingRejectReason.PersonVisible);

        s.ActAs(s.Trainer);
        var seen = Assert.Single(await s.Bundles().VersionsAsync(project));
        Assert.Equal((true, TrainingRejectReason.PersonVisible), (seen.Rejected, seen.Reason));

        s.ActAs(s.Admin);
        Assert.Equal(1, await Review(s).UndoAsync(no));
        Assert.Null(await ReasonAsync());
        await Review(s).RejectAsync(bundleId, TrainingRejectReason.Blurred);
        await Review(s).ApproveAsync(bundleId);
        Assert.Null(await ReasonAsync());
        await Review(s).RejectAsync(bundleId, TrainingRejectReason.Blurred);

        s.ActAs(s.Trainer);
        await s.Bundles().WithdrawAsync(project);
        Assert.Null(await ReasonAsync());
    }

    [Fact]
    public async Task AWaitingVersion_CarriesItsOutlines_FromTheFrozenBundle()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await ConfirmedAsync(s);
        s.ActAs(s.Admin);

        var item = Assert.Single(await Review(s).ListAsync());

        var shapes = Assert.IsType<TrainingReviewShapes>(item.Shapes);
        Assert.Equal(2, shapes.Holds.Count);
        Assert.All(shapes.Holds, hold => Assert.StartsWith("M", hold.Path));
        Assert.True(shapes.WholeImageChecked);
        Assert.Equal("Every hold outlined", TrainingReviewText.Checked(shapes));
        Assert.Null(TrainingReviewText.Remark(item with { Blurred = false }));
    }

    [Fact]
    public async Task NobodyButAnAdministrator_DecidesOrUndoes()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var bundleId = await ConfirmedAsync(s);
        s.ActAs(s.Admin);
        var decision = await Review(s).DecideWaitingAsync([bundleId], approve: true);

        s.ActAs(s.Trainer);
        await Assert.ThrowsAnyAsync<UnauthorizedAccessException>(() => Review(s).DecideWaitingAsync([bundleId], approve: false));
        await Assert.ThrowsAnyAsync<UnauthorizedAccessException>(() => Review(s).UndoAsync(decision));
    }

    [Theory]
    [InlineData("OwnPhoto", false, "Most of it will be painted grey")]
    [InlineData("Permission", true, "Somebody else took it")]
    [InlineData("OpenLicence", true, "Open licence, check the credit")]
    [InlineData("OwnPhoto", true, null)]
    public void TheRemark_SaysWhatToLookAtTwice(string source, bool whole, string? expected)
    {
        var shapes = new TrainingReviewShapes(10, 10, whole, 0, [], []);
        var item = new TrainingReviewItem(Guid.NewGuid(), 1, DateTimeOffset.UnixEpoch, source, null, null, null, null, false, false, null, false, shapes);

        Assert.Equal(expected, TrainingReviewText.Remark(item));
    }

    private static TrainingReviewService Review(TrainingScenario s) =>
        new(s.Harness.DbContextFactory, s.Gate(), s.Store, new TrainingReviewCache(), NullLogger<TrainingReviewService>.Instance);

    private async Task<Guid> ConfirmedAsync(TrainingScenario s, int seed = 1)
    {
        s.ActAs(s.Trainer);
        var id = await s.ReadyAsync(seed);
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        await using var db = h.CreateContext();
        return (await db.TrainingBundles.SingleAsync(b => b.ProjectId == id)).Id;
    }

    private async Task<Guid> ProjectOfAsync(Guid bundleId)
    {
        await using var db = h.CreateContext();
        return (await db.TrainingBundles.SingleAsync(b => b.Id == bundleId)).ProjectId;
    }

    private async Task<TrainingRejectReason?> ReasonAsync()
    {
        await using var db = h.CreateContext();
        return (await db.TrainingBundles.SingleAsync()).RejectionReason;
    }
}
