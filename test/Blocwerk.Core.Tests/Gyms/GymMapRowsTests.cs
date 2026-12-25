// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What becomes of a gym's stored map when an account or the gym goes.</summary>
public sealed class GymMapRowsTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ErasingOrMergingAnAccount_TakesTheirMarkOrMovesIt(bool merge)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await StoreAsync(h, w.GymId, w.Moderator.Id);
        var target = await GymKit.AccountAsync(h, "target");

        if (merge)
        {
            await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(w.Moderator.Id, target.Id);
        }
        else
        {
            h.ActingUser = w.Moderator;
            Assert.True(await DeletionFixture.CreateService(h, h.BetaStorage).DeleteAsync(w.Moderator.Id));
        }

        Guid? expected = merge ? target.Id : null;
        await using var db = h.CreateContext();
        Assert.Equal(expected, (await db.GymPlans.SingleAsync()).DraftById);
        Assert.Equal(expected, (await db.GymPlanVersions.SingleAsync()).PublishedById);
    }

    [Fact]
    public async Task ADeletedGym_TakesItsMapAlong()
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h);
        await StoreAsync(h, gymId, owner.Id);

        await GymKit.DeleteAsync(h, gymId);

        await using var db = h.CreateContext();
        Assert.Equal((0, 0, 0), (await db.GymPlans.CountAsync(), await db.GymPlanVersions.CountAsync(), await db.GymPlanPictures.CountAsync()));
    }

    private static async Task StoreAsync(WallTestHarness h, Guid gymId, Guid userId)
    {
        await using var db = h.CreateContext();
        db.GymPlans.Add(new GymPlan { GymId = gymId, Draft = "{}", Revision = 1, DraftById = userId, DraftAt = DateTimeOffset.UtcNow, PublishedNumber = 1 });
        db.GymPlanVersions.Add(new GymPlanVersion
        {
            GymId = gymId, Number = 1, Content = "{}", Summary = "First map", PublishedById = userId, PublishedAt = DateTimeOffset.UtcNow,
        });
        db.GymPlanPictures.Add(new GymPlanPicture { GymId = gymId, FloorId = Guid.NewGuid(), Content = [1], ContentType = "image/png" });
        await db.SaveChangesAsync();
    }
}
