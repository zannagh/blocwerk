// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static Blocwerk.Core.Tests.Public.PublicWallKit;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// How the public flag is stored and what follows from a change: one entry per change in the order of the changes, a
/// feed row so a visitor's stream decides again, the documents dropped, and what happens to the flag when the wall is
/// updated, changes hands or its owner's accounts are merged.
/// </summary>
public sealed class PublicWallFlagTests
{
    [Fact]
    public async Task GoingPrivate_DropsTheWallsPublicDocuments_AndNoOthers()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var store = new DataDocumentStore();
        var epoch = Guid.NewGuid();
        var other = Guid.NewGuid();
        store.Publish(Document(h.WallId, DocumentAudience.Public, epoch), epoch);
        store.Publish(Document(h.WallId, DocumentAudience.Members, epoch), epoch);
        store.Publish(Document(other, DocumentAudience.Public, epoch), epoch);
        await Service(h, store: store).MakePublicAsync(h.WallId, Confirmed);

        await Service(h, store: store).MakePrivateAsync(h.WallId);

        Assert.Null(store.Current(h.WallId, DocumentAudience.Public, "wall"));
        Assert.Null(store.Find(h.WallId, DocumentAudience.Public, "wall", "aa"));
        Assert.NotNull(store.Current(h.WallId, DocumentAudience.Members, "wall"));
        Assert.NotNull(store.Current(other, DocumentAudience.Public, "wall"));
    }

    [Fact]
    public async Task AWallThatChangesHands_WithoutTheNewOwnersDoing_IsPrivateAgain()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await Service(h).MakePublicAsync(h.WallId, Confirmed);
        await using var db = h.CreateContext();

        Assert.True(await PublicWalls.ClearOnHandoverAsync(db, h.WallId, NullLogger.Instance, default));
        Assert.False(await PublicWalls.ClearOnHandoverAsync(db, h.WallId, NullLogger.Instance, default));

        Assert.False(await FlagAsync(h));
        Assert.Equal(
            [(ActivityType.WallMadePublic, h.Owner.Id), (ActivityType.WallMadePrivate, Blocwerk.Core.Helpers.GhostUser.Id)],
            await AuditAsync(h));
    }

    [Fact]
    public async Task EachChange_HasOneEntry_InTheOrderOfTheChanges_AndACallThatChangesNothingHasNone()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var service = Service(h);

        await service.MakePublicAsync(h.WallId, Confirmed);
        await service.MakePublicAsync(h.WallId, Confirmed);
        await service.MakePrivateAsync(h.WallId);
        await service.MakePrivateAsync(h.WallId);
        await service.MakePublicAsync(h.WallId, Confirmed);

        Assert.Equal(
            [ActivityType.WallMadePublic, ActivityType.WallMadePrivate, ActivityType.WallMadePublic],
            (await AuditAsync(h)).Select(a => a.Type).ToArray());
        Assert.True(await FlagAsync(h));
    }

    [Fact]
    public async Task TheStatement_ChangesTheFlagOnlyWhereItDiffers_SoASecondOverlappingCallChangesNothing()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await using var db = h.CreateContext();
        var wall = await db.Walls.IgnoreQueryFilters().AsNoTracking().SingleAsync(w => w.Id == h.WallId);
        await using var transaction = await db.Database.BeginTransactionAsync();

        // Both calls read the wall as private before either wrote: only the first changes it.
        Assert.True(await PublicWalls.SetAsync(db, wall, h.Owner.Id, true, NullLogger.Instance, default));
        Assert.False(await PublicWalls.SetAsync(db, wall, h.Owner.Id, true, NullLogger.Instance, default));
        Assert.False(await PublicWalls.SetAsync(db, wall, Guid.NewGuid(), false, NullLogger.Instance, default));
        await transaction.CommitAsync();

        Assert.True(await FlagAsync(h));
    }

    [Fact]
    public async Task AChange_AppendsWallUpdated_SoAVisitorsStreamDecidesAgain_AndNamesNobody()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);

        await Service(h).MakePublicAsync(h.WallId, Confirmed);
        await Service(h).MakePrivateAsync(h.WallId);

        await using var db = h.CreateContext();
        var rows = await db.WallChanges.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.WallId == h.WallId && c.Kind == Blocwerk.Contracts.Feed.FeedKinds.WallUpdated).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Null(r.ActorUserId));
    }

    [Fact]
    public async Task AnAccountMerge_KeepsTheWallPublic_BecauseItsOwnerIsTheSamePerson()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await Service(h).MakePublicAsync(h.WallId, Confirmed);
        var target = new User { Identifier = "same-person@test", DisplayName = "Same person" };
        await using (var db = h.CreateContext())
        {
            db.Users.Add(target);
            await db.SaveChangesAsync();
        }

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(h.Owner.Id, target.Id);

        await using var check = h.CreateContext();
        Assert.Equal(target.Id, await check.Walls.IgnoreQueryFilters().Where(w => w.Id == h.WallId).Select(w => w.OwnerId).SingleAsync());
        Assert.True(await FlagAsync(h));
    }

    [Fact]
    public async Task AWallInUpdateMode_ReadsAsPrivate_UntilTheUpdateEnds()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        await Service(h).MakePublicAsync(h.WallId, Confirmed);

        await SetUpdateModeAsync(h, true);
        Assert.Equal(WallReadGrantKind.None, await GrantAsync(h, PublicWallsSwitch.On));
        await using (var db = new PublicOnlyDbContextFactory(h.RootContextFactory, PublicWallsSwitch.On).CreateDbContext())
        {
            Assert.Empty(await db.Walls.ToListAsync());
            Assert.Empty(await db.Holds.ToListAsync());
        }

        await SetUpdateModeAsync(h, false);
        Assert.Equal(WallReadGrantKind.Public, await GrantAsync(h, PublicWallsSwitch.On));
    }

    [Fact]
    public async Task AFlaggedDemoWall_CanAlwaysBeMadePrivate()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await using (var db = h.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == h.WallId)
                .ExecuteUpdateAsync(u => u.SetProperty(w => w.IsDemo, true).SetProperty(w => w.IsPublic, true));
        }

        Assert.True(await Service(h).MakePrivateAsync(h.WallId));
        Assert.False(await Service(h).MakePrivateAsync(h.WallId));

        Assert.False(await FlagAsync(h));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenTheWallChangedHands_BetweenTheReadAndTheStatement_TheCallIsRefused_NotReportedAsDone(bool makePublic)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        if (!makePublic)
        {
            await Service(h).MakePublicAsync(h.WallId, Confirmed);
        }

        // The state such a call finds: it read the wall while its caller owned it, and the owner is somebody else now.
        var former = h.Owner;
        var next = await h.AddMemberAsync("next-owner@test", WallRole.Admin);
        await using var db = h.CreateContext();
        var read = await db.Walls.IgnoreQueryFilters().AsNoTracking().SingleAsync(w => w.Id == h.WallId);
        await db.Walls.IgnoreQueryFilters().Where(w => w.Id == h.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.OwnerId, next.Id));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(h).ChangeAsync(db, read, former, makePublic, default));

        Assert.Equal(!makePublic, await FlagAsync(h));
    }

    private static async Task SetUpdateModeAsync(WallTestHarness h, bool on)
    {
        await using var db = h.CreateContext();
        await db.Walls.IgnoreQueryFilters().Where(w => w.Id == h.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.UnderMaintenance, on));
    }

    private static StoredDataDocument Document(Guid wallId, DocumentAudience audience, Guid epoch)
    {
        var mark = new Blocwerk.Core.Feed.FeedCursor(epoch, new Blocwerk.Core.Feed.FeedPosition(null, 1));
        return new StoredDataDocument(wallId, audience, "wall", "aa", [1], [1], mark, mark, [], []);
    }
}
