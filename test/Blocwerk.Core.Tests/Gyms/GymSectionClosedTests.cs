// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Core.Visits;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// A gym's section is no wall to anybody. The gym's owner is the hard case: they own its row, and every rule that asks
/// for a wall's owner would let them in.
/// </summary>
public sealed class GymSectionClosedTests
{
    [Fact]
    public Task TheWallFilter_LeavesSectionsOut_ButForTheOneThatWasOpened() => FilterAsync(new WallTestHarness());

    [Fact]
    public async Task AVisitorOfPublicWalls_FindsNoSection_AndNothingInIt()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using var db = new PublicOnlyDbContextFactory(h.RootContextFactory, PublicWallsSwitch.On).CreateDbContext();

        Assert.Empty(await db.Walls.ToListAsync());
        Assert.Empty(await db.Boulders.ToListAsync());
        Assert.False((await PublicWalls.GrantAsync(db, w.SectionId)).IsGranted);
        Assert.False(await GymClimberAccess.OpenAsync(db, w.SectionId, w.Moderator.Id, SectionAccess.Read));
        Assert.Throws<InvalidOperationException>(() => db.OpenSection(w.SectionId, SectionAccess.Read));
    }

    [Fact]
    public async Task ASectionTurnedIntoAWall_IsRefusedAsAnyChangeOfTheSection()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        Assert.False(await SavesAsync(h, w, null, db => db.Walls.IgnoreQueryFilters().Single(x => x.Id == w.SectionId).Kind = WallKind.Board));
    }

    [Fact]
    public async Task ItsOwner_AndTheGymsPeople_HaveNoWallRightsOnIt()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using var db = h.CreateContext();
        foreach (var who in new[] { w.Owner.Id, w.Moderator.Id })
        {
            db.CurrentUserId = who;
            Assert.False(await WallAdminGuard.IsWallAdminAsync(db, w.SectionId, who, default));
            Assert.False(await WallAdminGuard.IsWallModeratorOrAboveAsync(db, w.SectionId, who, default));
            Assert.Null(await GymWallAccess.RoleAsync(db, w.SectionId, who));
            Assert.Null(await FeedViewers.ForUserAsync(db, w.SectionId, who));
            var refused = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => WallAdminGuard.EnsureWallAdminAsync(db, w.SectionId, who, default));
            Assert.Equal(SectionGuard.Refusal, refused.Message);
        }
    }

    [Fact]
    public async Task ItsOwner_CannotShareIt_PublishIt_OrInviteToIt()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        h.ActingUser = w.Owner;

        await RefusedAsync(() => h.WallService.GetOrCreateJoinTokenAsync(w.SectionId));
        await RefusedAsync(() => h.WallService.RotateJoinTokenAsync(w.SectionId));
        await RefusedAsync(() => PublicWallKit.Service(h).MakePublicAsync(w.SectionId, PublicWallKit.Confirmed));
        await RefusedAsync(() => new WallVisitService(h.DbContextFactory, h.CurrentUser, NullLogger<WallVisitService>.Instance).CreateAsync(w.SectionId));

        Assert.Empty(await h.WallService.GetMyWallsAsync());
        Assert.Empty(await GymKit.ServiceAs(h, w.Owner).WallsAsync(w.GymId));
        var stored = await SectionKit.StoredAsync(h, w.SectionId);
        Assert.Equal((null, null, false), (stored.JoinToken, stored.ShareToken, PublicWalls.IsFlagged(stored)));
    }

    // A save into a section, by a service that reads past the filter: only the stamp for that section and for writing passes.
    [Theory]
    [InlineData(null, false, false)]
    [InlineData(SectionAccess.Read, false, false)]
    [InlineData(SectionAccess.TakePart, true, false)]
    [InlineData(SectionAccess.Manage, true, true)]
    public async Task ASaveIntoASection_NeedsItOpenedForThat(SectionAccess? access, bool content, bool section)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);

        Assert.Equal(content, await SavesAsync(h, w, access, db => db.Boulders.Add(new Boulder { WallId = w.SectionId, Name = "New", CreatedByUserId = w.Moderator.Id })));
        Assert.Equal(content, await SavesAsync(h, w, access, db => db.BoulderComments.Add(new BoulderComment { BoulderId = w.BoulderId, UserId = w.Moderator.Id, Text = "Nice" })));
        Assert.Equal(content, await SavesAsync(h, w, access, db => db.Boulders.IgnoreQueryFilters().Single(b => b.Id == w.BoulderId).Name = "Renamed"));
        Assert.Equal(section, await SavesAsync(h, w, access, db => db.Walls.IgnoreQueryFilters().Single(x => x.Id == w.SectionId).Name = "Renamed"));
    }

    [Fact]
    public async Task OpeningOneSection_OpensNoOther_AndAnArchivedOneTakesNothingNew()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var service = SectionKit.SectionsAs(h, w.Moderator);
        var other = await service.AddAsync(w.GymId, "Slab");
        Assert.False(await SavesAsync(h, w, SectionAccess.Manage, db => db.Boulders.Add(new Boulder { WallId = other.Id, Name = "New", CreatedByUserId = w.Moderator.Id })));

        await service.SetArchivedAsync(w.SectionId, true);
        await using var db = h.CreateContext();
        db.CurrentUserId = w.Moderator.Id;
        Assert.False(await GymClimberAccess.OpenAsync(db, w.SectionId, w.Moderator.Id, SectionAccess.TakePart));
        Assert.True(await GymClimberAccess.OpenAsync(db, w.SectionId, w.Moderator.Id, SectionAccess.Read));
    }

    internal static async Task FilterAsync(WallTestHarness harness)
    {
        using var h = harness;
        var w = await SectionKit.WorldAsync(h);
        var other = await SectionKit.SectionsAs(h, w.Moderator).AddAsync(w.GymId, "Slab");
        var stranger = await GymKit.AccountAsync(h, "stranger");
        foreach (var who in new[] { Guid.Empty, w.Owner.Id, w.Moderator.Id, stranger.Id })
        {
            await using var closed = h.CreateContext();
            closed.CurrentUserId = who;
            Assert.Empty(await closed.Walls.ToListAsync());
        }

        await using var db = h.CreateContext();
        db.CurrentUserId = stranger.Id;
        Assert.False(await GymClimberAccess.OpenAsync(db, w.SectionId, stranger.Id, SectionAccess.Manage));
        Assert.Empty(await db.Walls.ToListAsync());

        db.CurrentUserId = w.Moderator.Id;
        Assert.True(await GymClimberAccess.OpenAsync(db, w.SectionId, w.Moderator.Id, SectionAccess.Read));
        Assert.Equal([w.SectionId], await db.Walls.Select(x => x.Id).ToListAsync());
        Assert.NotEqual(other.Id, w.SectionId);
    }

    private static async Task RefusedAsync(Func<Task> act) =>
        Assert.Equal(SectionGuard.Refusal, (await Assert.ThrowsAsync<UnauthorizedAccessException>(act)).Message);

    private static async Task<bool> SavesAsync(WallTestHarness h, SectionWorld w, SectionAccess? access, Action<BlocwerkDbContext> change)
    {
        await using var db = h.CreateContext();
        db.CurrentUserId = w.Moderator.Id;
        if (access is { } asked)
        {
            Assert.True(await GymClimberAccess.OpenAsync(db, w.SectionId, w.Moderator.Id, asked));
        }

        change(db);
        try
        {
            await db.SaveChangesAsync();
            return true;
        }
        catch (UnauthorizedAccessException ex) when (ex.Message == SectionWriteInterceptor.Refusal)
        {
            return false;
        }
    }
}
