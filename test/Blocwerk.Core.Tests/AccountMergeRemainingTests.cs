// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Core.Tests.Refresh;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>Joining two accounts: setter credits, reports, tools and devices follow, and when a merge is refused.</summary>
public sealed class AccountMergeRemainingTests
{
    [Fact]
    public Task Everything_Follows_Sqlite() => EverythingAsync(new WallTestHarness());

    [PostgresFact]
    public Task Everything_Follows_Postgres() => EverythingAsync(new WallTestHarness(PostgresTestDatabase.Create()));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASuspendedAccount_IsNeverMerged(bool sourceSuspended)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (source, target) = await AccountsAsync(h);
        await using (var db = h.CreateContext())
        {
            var suspended = sourceSuspended ? source.Id : target.Id;
            (await db.Users.SingleAsync(u => u.Id == suspended)).SuspendedAt = DateTimeOffset.UtcNow;
            db.WallMembers.Add(new WallMember { WallId = h.WallId, UserId = source.Id, Role = WallRole.Moderator });
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<AccountMergeRefusedException>(() => MergeAsync(h, source, target));

        await using var after = h.CreateContext();
        Assert.Equal(2, await after.Users.IgnoreQueryFilters().CountAsync(u => u.Id == source.Id || u.Id == target.Id));
        Assert.True(await after.WallMembers.AnyAsync(m => m.UserId == source.Id && m.Role == WallRole.Moderator));
        Assert.False(await after.WallMembers.AnyAsync(m => m.UserId == target.Id));
    }

    [Fact]
    public async Task Reports_FollowThePerson_AndOneBetweenTheTwoIsWithdrawn()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (source, target) = await AccountsAsync(h);
        var other = await GymKit.AccountAsync(h, "other");
        var filed = Report(h, source.Id, other.Id);
        var about = Report(h, other.Id, source.Id);
        var between = Report(h, source.Id, target.Id);
        var betweenBack = Report(h, target.Id, source.Id);
        var betweenClosed = Report(h, target.Id, source.Id, ReportStatus.Dismissed, other.Id);
        var handled = Report(h, other.Id, null, ReportStatus.Removed, source.Id);
        await using (var db = h.CreateContext())
        {
            db.ContentReports.AddRange(filed, about, between, betweenBack, betweenClosed, handled);
            await db.SaveChangesAsync();
        }

        await MergeAsync(h, source, target);

        await using var after = h.CreateContext();
        var rows = await after.ContentReports.ToDictionaryAsync(r => r.Id);
        Assert.Equal(6, rows.Count);
        Assert.Equal((target.Id, (Guid?)other.Id, ReportStatus.Open), (rows[filed.Id].ReporterId, rows[filed.Id].TargetUserId, rows[filed.Id].Status));
        Assert.Equal((other.Id, (Guid?)target.Id, target.Id), (rows[about.Id].ReporterId, rows[about.Id].TargetUserId, rows[about.Id].TargetId));
        Assert.Equal(ReportStatus.Open, rows[about.Id].Status);
        Assert.All([rows[between.Id], rows[betweenBack.Id]], r =>
        {
            Assert.Equal((ReportStatus.Withdrawn, (Guid?)null), (r.Status, r.HandledById));
            Assert.NotNull(r.HandledAt);
        });
        Assert.Equal((ReportStatus.Dismissed, (Guid?)other.Id), (rows[betweenClosed.Id].Status, rows[betweenClosed.Id].HandledById));
        Assert.Equal((ReportStatus.Removed, (Guid?)target.Id), (rows[handled.Id].Status, rows[handled.Id].HandledById));
    }

    [Fact]
    public async Task AWallUpdateUnderWay_GoesOn_AndCanStillBeDiscarded()
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        s.Capture.Client.IsConfigured = false;
        await s.SeedWallAsync();
        var view = await s.PrepareAsync();
        Assert.NotNull(await WallUpdateSessionFixture.Sessions(h).GetOpenSessionAsync(h.WallId));
        var target = await GymKit.AccountAsync(h, "target");

        await MergeAsync(h, h.Owner, target);

        h.ActingUser = target;
        await using (var db = h.CreateContext())
        {
            Assert.Equal(target.Id, (await db.WallRefreshes.SingleAsync()).CreatedByUserId);
            var session = await db.WallUpdateSessions.SingleAsync();
            Assert.Equal(target.Id, session.CreatedByUserId);
            Assert.NotEqual(h.Owner.Id, session.LastActiveByUserId);
        }

        await s.Service.DiscardAsync(view.Id);

        await using var after = h.CreateContext();
        Assert.Equal(WallRefreshStatus.Discarded, (await after.WallRefreshes.SingleAsync()).Status);
        Assert.Null(await WallUpdateSessionFixture.Sessions(h).GetOpenSessionAsync(h.WallId));
    }

    private static async Task EverythingAsync(WallTestHarness harness)
    {
        using var h = harness;
        var holds = await h.SeedWallAsync(holdCount: 2);
        var both = await StructureFeedKit.SeedBoulderAsync(h, holds[0].Id);
        var sourceOnly = await StructureFeedKit.SeedBoulderAsync(h, holds[1].Id);
        var (source, target) = await AccountsAsync(h);
        await SeedAsync(h, source, target, both, sourceOnly);

        await MergeAsync(h, source, target);

        await using var after = h.CreateContext();
        Assert.False(await after.Users.IgnoreQueryFilters().AnyAsync(u => u.Id == source.Id));
        Assert.Equal(
            new[] { both.Id, sourceOnly.Id }.Order(),
            (await after.BoulderSetters.Where(s => s.UserId == target.Id).Select(s => s.BoulderId).ToListAsync()).Order());
        Assert.Equal(target.Id, (await after.HoldManufacturers.SingleAsync(m => m.Name == "Maker")).CreatedByUserId);
        Assert.Equal(target.Id, (await after.HoldProducts.SingleAsync(p => p.Name == "Sloper")).CreatedByUserId);
        Assert.Equal(target.Id, (await after.GpuRunners.SingleAsync()).OwnerUserId);
        Assert.Equal(target.Id, (await after.GpuRunnerApprovals.SingleAsync()).ApprovedByUserId);
        Assert.Equal(target.Id, (await after.WallCaptures.SingleAsync()).CreatedByUserId);
        Assert.Equal(target.Id, (await after.ApnsDevices.SingleAsync()).UserId);
        Assert.Equal(target.Id, (await after.PushSubscriptions.SingleAsync()).UserId);
        Assert.Equal(2, await after.DeviceWriteReceipts.CountAsync(r => r.UserId == target.Id));
        Assert.Equal(target.Id, (await after.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == h.WallId)).MaintenanceByUserId);
    }

    private static async Task SeedAsync(WallTestHarness h, User source, User target, Boulder both, Boulder sourceOnly)
    {
        var request = Guid.NewGuid();
        await using var db = h.CreateContext();
        db.BoulderSetters.AddRange(Credit(both, source), Credit(both, target), Credit(sourceOnly, source));
        var maker = new HoldManufacturer { Name = "Maker", CreatedByUserId = source.Id };
        var key = new ApiKey { Name = "iPhone", UserId = source.Id, KeyHash = "hash", Prefix = "bwk_0123", IsDevice = true };
        db.AddRange(maker, key);
        db.HoldProducts.Add(new HoldProduct { ManufacturerId = maker.Id, Name = "Sloper", CreatedByUserId = source.Id });
        var runner = new GpuRunner { Name = "Attic", KeyHash = "runner", KeyPrefix = "r", OwnerUserId = source.Id };
        db.GpuRunners.Add(runner);
        db.GpuRunnerApprovals.Add(new GpuRunnerApproval { WallId = h.WallId, RunnerId = runner.Id, ApprovedByUserId = source.Id });
        db.WallCaptures.Add(new WallCapture { WallId = h.WallId, CreatedByUserId = source.Id });
        db.ApnsDevices.Add(new ApnsDevice { UserId = source.Id, ApiKeyId = key.Id, Token = "token" });
        db.PushSubscriptions.Add(new PushSubscription { UserId = source.Id, Endpoint = "https://push.test/1", P256dh = "p", Auth = "a" });
        db.DeviceWriteReceipts.AddRange(Receipt(source, request), Receipt(target, request), Receipt(source, Guid.NewGuid()));
        var wall = await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == h.WallId);
        (wall.UnderMaintenance, wall.MaintenanceByUserId) = (true, source.Id);
        await db.SaveChangesAsync();
    }

    private static async Task<(User Source, User Target)> AccountsAsync(WallTestHarness h) =>
        (await GymKit.AccountAsync(h, "source"), await GymKit.AccountAsync(h, "target"));

    private static Task MergeAsync(WallTestHarness h, User source, User target) =>
        new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(source.Id, target.Id);

    private static BoulderSetter Credit(Boulder boulder, User user) => new() { BoulderId = boulder.Id, UserId = user.Id };

    private static DeviceWriteReceipt Receipt(User user, Guid request) => new() { UserId = user.Id, ClientRequestId = request, Kind = "gallery" };

    private static ContentReport Report(WallTestHarness h, Guid reporter, Guid? about, ReportStatus status = ReportStatus.Open, Guid? handledBy = null) => new()
    {
        WallId = h.WallId,
        ReporterId = reporter,
        TargetKind = about is null ? ReportTargetKind.Boulder : ReportTargetKind.Person,
        TargetId = about ?? Guid.NewGuid(),
        TargetUserId = about,
        Reason = ReportReason.Other,
        Status = status,
        HandledById = handledBy,
    };
}
