// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// The per-wall "public" flag: the owner only (not another admin), only with the instance switch on and the whole
/// checklist, never the demo wall or from a kiosk tablet, each change with its audit entry, and off at once.
/// </summary>
public sealed class PublicWallServiceTests
{
    private static readonly PublicWallChecklist Confirmed = new(true, true, true);

    [Fact]
    public async Task TheOwner_MakesTheWallPublic_AndPrivateAgain_EachWithAnAuditEntry()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var service = Service(h);

        Assert.Equal(new PublicWallState(true, false), await service.StateAsync(h.WallId));
        await service.MakePublicAsync(h.WallId, Confirmed);
        await service.MakePublicAsync(h.WallId, Confirmed);
        Assert.Equal(new PublicWallState(true, true), await service.StateAsync(h.WallId));
        Assert.Equal(WallReadGrantKind.Public, await GrantAsync(h, PublicWallsSwitch.On));

        await service.MakePrivateAsync(h.WallId);
        await service.MakePrivateAsync(h.WallId);

        Assert.Equal(new PublicWallState(true, false), await service.StateAsync(h.WallId));
        Assert.Equal(WallReadGrantKind.None, await GrantAsync(h, PublicWallsSwitch.On));
        Assert.Equal(
            [(ActivityType.WallMadePublic, h.Owner.Id), (ActivityType.WallMadePrivate, h.Owner.Id)],
            await AuditAsync(h));
    }

    [Theory]
    [InlineData(WallRole.Admin)]
    [InlineData(WallRole.Moderator)]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Guest)]
    public async Task AnybodyButTheOwner_IsRefused_AnAdminIncluded(WallRole role)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await Service(h).MakePublicAsync(h.WallId, Confirmed);
        h.ActingUser = await h.AddMemberAsync("other@test", role);
        var service = Service(h);

        Assert.Equal(PublicWallState.Hidden, await service.StateAsync(h.WallId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.MakePrivateAsync(h.WallId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.MakePublicAsync(h.WallId, Confirmed));

        Assert.True(await FlagAsync(h));
        Assert.Single(await AuditAsync(h));
    }

    [Fact]
    public async Task WithTheSwitchOff_TheSettingIsHidden_AndGoingPublicIsRefused()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var service = Service(h, PublicWallsSwitch.Off);

        Assert.Equal(PublicWallState.Hidden, await service.StateAsync(h.WallId));
        var ex = await Assert.ThrowsAsync<UserFacingException>(() => service.MakePublicAsync(h.WallId, Confirmed));

        Assert.Equal(PublicWallService.SwitchedOff, ex.Message);
        Assert.False(await FlagAsync(h));
        Assert.Empty(await AuditAsync(h));
    }

    [Fact]
    public async Task AWallFlaggedPublic_ReadsAsPrivate_OnceTheSwitchIsOff_AndCanStillBeMadePrivate()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await Service(h).MakePublicAsync(h.WallId, Confirmed);

        Assert.Equal(WallReadGrantKind.None, await GrantAsync(h, PublicWallsSwitch.Off));
        await using (var closed = new PublicOnlyDbContextFactory(h.RootContextFactory, PublicWallsSwitch.Off).CreateDbContext())
        {
            Assert.Empty(await closed.Walls.ToListAsync());
        }

        Assert.Equal(new PublicWallState(true, true, SwitchedOn: false), await Service(h, PublicWallsSwitch.Off).StateAsync(h.WallId));
        await Service(h, PublicWallsSwitch.Off).MakePrivateAsync(h.WallId);

        Assert.False(await FlagAsync(h));
        Assert.Equal(PublicWallState.Hidden, await Service(h, PublicWallsSwitch.Off).StateAsync(h.WallId));
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public async Task AnIncompleteChecklist_IsRefused(bool visitors, bool photos, bool setters)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);

        var ex = await Assert.ThrowsAsync<UserFacingException>(
            () => Service(h).MakePublicAsync(h.WallId, new PublicWallChecklist(visitors, photos, setters)));

        Assert.Equal(PublicWallService.ChecklistRefusal, ex.Message);
        Assert.False(await FlagAsync(h));
    }

    [Fact]
    public async Task TheDemoWall_IsClosed_AndItsSettingHidden()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await using (var db = h.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == h.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.IsDemo, true));
        }

        var ex = await Assert.ThrowsAsync<UserFacingException>(() => Service(h).MakePublicAsync(h.WallId, Confirmed));

        Assert.Equal(PublicWallService.DemoRefusal, ex.Message);
        Assert.Equal(PublicWallState.Hidden, await Service(h).StateAsync(h.WallId));
        Assert.False(await FlagAsync(h));
    }

    [Fact]
    public async Task AKioskTablet_ChangesNothing_EvenActingAsTheOwner()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(h.WallId);
        var service = Service(h, kiosk: kiosk);

        Assert.Equal(PublicWallState.Hidden, await service.StateAsync(h.WallId));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => service.MakePublicAsync(h.WallId, Confirmed));
        Assert.False(await FlagAsync(h));
    }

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

        Assert.True(await PublicWalls.ClearOnHandoverAsync(db, h.WallId, default));
        Assert.False(await PublicWalls.ClearOnHandoverAsync(db, h.WallId, default));

        Assert.False(await FlagAsync(h));
        Assert.Equal(
            [(ActivityType.WallMadePublic, h.Owner.Id), (ActivityType.WallMadePrivate, Blocwerk.Core.Helpers.GhostUser.Id)],
            await AuditAsync(h));
    }

    [Theory]
    [InlineData("0.0.0.0/0")]
    [InlineData("::/0")]
    [InlineData("0.0.0.0/1")]
    [InlineData("128.0.0.0/1")]
    [InlineData("64.0.0.0/7")]
    [InlineData("2000::/3")]
    [InlineData("fd00::/15")]
    public void AProxyNetworkThatIsTooWide_StopsTheStart_AloneOrBesideARealProxy(string wide)
    {
        Assert.Throws<InvalidOperationException>(() => Blocwerk.Core.Configuration.PublicWallsSettings.Checked(true, false, [wide]));
        var ex = Assert.Throws<InvalidOperationException>(
            () => Blocwerk.Core.Configuration.PublicWallsSettings.Checked(true, false, ["10.0.0.2", wide]));
        Assert.Contains(wide, ex.Message, StringComparison.Ordinal);
        Assert.Contains("/8", ex.Message, StringComparison.Ordinal);
        Assert.True(Blocwerk.Core.Configuration.PublicWallsSettings.Checked(true, true, [wide]).Enabled);
        Assert.False(Blocwerk.Core.Configuration.PublicWallsSettings.Checked(false, false, [wide]).Enabled);
    }

    [Fact]
    public void ANarrowNetwork_AndASingleAddress_AreTrustedProxies()
    {
        Assert.True(Blocwerk.Core.Configuration.PublicWallsSettings.Checked(true, false, ["10.0.0.0/8", "fd00:1::/16", "10.0.0.2", "::1"]).Enabled);
        Assert.Same(PublicWallsSwitch.Off, PublicWallsSwitch.Of(Blocwerk.Core.Configuration.PublicWallsSettings.Off));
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

    private static PublicWallService Service(
        WallTestHarness h, PublicWallsSwitch? publicWalls = null, DataDocumentStore? store = null, IKioskContext? kiosk = null) =>
        new(h.DbContextFactory, h.CurrentUser, publicWalls ?? PublicWallsSwitch.On, store ?? new DataDocumentStore(),
            NullLogger<PublicWallService>.Instance, kiosk);

    private static async Task<WallReadGrantKind> GrantAsync(WallTestHarness h, PublicWallsSwitch publicWalls)
    {
        await using var db = new PublicOnlyDbContextFactory(h.RootContextFactory, publicWalls).CreateDbContext();
        return (await PublicWalls.GrantAsync(db, h.WallId)).Kind;
    }

    private static async Task<bool> FlagAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return PublicWalls.IsFlagged(await db.Walls.IgnoreQueryFilters().AsNoTracking().SingleAsync(w => w.Id == h.WallId));
    }

    private static async Task<List<(ActivityType Type, Guid UserId)>> AuditAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var entries = await db.ActivityLog.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.WallId == h.WallId && (a.Type == ActivityType.WallMadePublic || a.Type == ActivityType.WallMadePrivate))
            .ToListAsync();
        return entries.OrderBy(a => a.Timestamp).Select(a => (a.Type, a.UserId)).ToList();
    }
}
