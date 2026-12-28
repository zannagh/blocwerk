// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Claims on a gym when two accounts are joined, when an account is erased, and what the sweep leaves.</summary>
public sealed class GymClaimAccountTests
{
    [Fact]
    public async Task JoiningTwoAccounts_KeepsWhatEitherDecided_AndOneWaitingClaimPerGym()
    {
        using var h = new WallTestHarness();
        var (source, target, other) = (await GymKit.AccountAsync(h, "source"), await GymKit.AccountAsync(h, "target"), await GymKit.AccountAsync(h, "other"));
        var (gymId, _) = await GymKit.GymAsync(h);
        await using (var db = h.CreateContext())
        {
            db.GymClaims.AddRange(Claim(gymId, source.Id, "Claimed"), Claim(gymId, other.Id, "Decided", source.Id), Claim(gymId, target.Id, "Own"));
            await db.SaveChangesAsync();
        }

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(source.Id, target.Id);

        await using var after = h.CreateContext();
        var rows = await after.GymClaims.OrderBy(c => c.Reason).ToListAsync();
        Assert.Equal(
            [("Decided", other.Id, target.Id), ("Own", target.Id, null)],
            rows.Select(c => (c.Reason, c.UserId, c.DecidedByUserId)));
    }

    [Fact]
    public async Task AnErasedAccount_TakesItsClaimsAndTheirTextWithIt_AndLeavesWhatItDecidedWithoutItsName()
    {
        using var h = new WallTestHarness();
        var (gone, other, decider) = (await GymKit.AccountAsync(h, "gone"), await GymKit.AccountAsync(h, "other"), await GymKit.AccountAsync(h, "decider"));
        var (gymId, _) = await GymKit.GymAsync(h);
        await using (var db = h.CreateContext())
        {
            db.GymClaims.AddRange(Claim(gymId, gone.Id, "About me"), Claim(gymId, other.Id, "Decided by them", decider.Id));
            await db.SaveChangesAsync();
        }

        await using (var db = h.CreateContext())
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await GymAccountChanges.EraseAsync(db, decider.Id, NullLogger.Instance, default);
            await GymAccountChanges.EraseAsync(db, gone.Id, NullLogger.Instance, default);
            await transaction.CommitAsync();
        }

        await using var after = h.CreateContext();
        var left = Assert.Single(await after.GymClaims.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(("Decided by them", other.Id, null), (left.Reason, left.UserId, left.DecidedByUserId));
    }

    [Fact]
    public async Task AClaimTakenBack_IsSweptOnceItNoLongerCountsForTheDay()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h);
        var now = DateTimeOffset.UtcNow;
        await using (var db = h.CreateContext())
        {
            db.GymClaims.AddRange(
                Claim(gymId, sam.Id, "taken back", status: GymRequestStatus.Withdrawn, made: now.AddHours(-25)),
                Claim(gymId, sam.Id, "still counts", status: GymRequestStatus.Withdrawn, made: now.AddHours(-23)),
                Claim(gymId, sam.Id, "waiting", made: now.AddDays(-9)));
            await db.SaveChangesAsync();
        }

        await using (var db = h.CreateContext())
        {
            Assert.Equal(1, await GymLeftovers.SweepAsync(db, now, default));
        }

        await using var after = h.CreateContext();
        Assert.Equal(["still counts", "waiting"], await after.GymClaims.IgnoreQueryFilters().Select(c => c.Reason).OrderBy(r => r).ToListAsync());
    }

    private static GymClaim Claim(Guid gymId, Guid userId, string reason, Guid? decidedBy = null, GymRequestStatus? status = null, DateTimeOffset? made = null) => new()
    {
        GymId = gymId, UserId = userId, Reason = reason, DecidedByUserId = decidedBy,
        Status = status ?? (decidedBy is null ? GymRequestStatus.Pending : GymRequestStatus.Declined), CreatedAt = made ?? DateTimeOffset.UtcNow,
    };
}
