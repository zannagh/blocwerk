// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using static Blocwerk.Core.Tests.Gyms.SectionBoulderServiceTests;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Where a section's boulder stands on the gym's map: what is stored, who may set it and who reads it.</summary>
public sealed class SectionBoulderPlaceTests
{
    private static readonly SectionBoulderInput Red6A = new("6A", "red");

    [Fact]
    public async Task APlace_IsAdded_Moved_TakenAway_AndLeftByAnInputWithoutOne()
    {
        using var h = new WallTestHarness();
        var w = await PublishedAsync(h);
        var service = BouldersAs(h, w.Moderator);

        var added = await service.AddAsync(w.SectionId, Red6A with { Place = At(2, 3) });
        Assert.Equal(new SectionBoulderPlace(2, 3), added.Place);

        Assert.Equal(new SectionBoulderPlace(4.123, 1.5), (await service.EditAsync(added.Id, Red6A with { Place = At(4.12345, 1.5) })).Place);
        Assert.Equal(new SectionBoulderPlace(4.123, 1.5), (await service.EditAsync(added.Id, Red6A)).Place);
        Assert.Equal(new SectionBoulderPlace(4.123, 1.5), (await service.GetAsync(added.Id))!.Boulder.Place);
        Assert.Null((await service.EditAsync(added.Id, Red6A with { Place = new SectionBoulderPlaceChange(null) })).Place);
        Assert.Null((await service.GetAsync(added.Id))!.Boulder.Place);
    }

    [Theory]
    [InlineData(8, 8)]
    [InlineData(double.NaN, 2)]
    [InlineData(2, double.PositiveInfinity)]
    public async Task APlaceThatIsNotInsideTheSection_IsRefused_AndNothingIsStored(double x, double y)
    {
        using var h = new WallTestHarness();
        var w = await PublishedAsync(h);

        await RefusedAsync(h, w, At(x, y));

        Assert.Equal([w.BoulderId], (await BouldersAs(h, w.Moderator).ListAsync(w.SectionId))!.Boulders.Select(b => b.Id));
    }

    [Fact]
    public async Task ClimbingWallsMatsAndStairs_AreOnlyDrawn_APlaceIsTakenAnywhereInASlantedSection()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        GymMapPoint[] slanted = [new(1, 3), new(6, 1), new(11, 4), new(9, 9), new(5, 7), new(2, 8)];
        var floor = GymMapKit.Floor(new GymMapSection(w.SectionId, null, slanted)) with
        {
            Climbing = [new(Guid.NewGuid(), [slanted[0], slanted[1], slanted[2], new(6, 3.5)])],
            Mats = [new(Guid.NewGuid(), [new(2, 5), new(9, 5), new(9, 12), new(2, 12)])],
            Stairs = [new(Guid.NewGuid(), 8, 6, 1, 2, 30)],
        };
        await GymMapKit.PublishAsync(h, w.Moderator, w.GymId, new([floor]));
        var service = BouldersAs(h, w.Moderator);

        // On the climbing wall, beside it, on the mats, on the stairs.
        foreach (var (x, y) in new[] { (6d, 2d), (3d, 4.5), (4d, 6d), (8d, 6d) })
        {
            Assert.Equal(new SectionBoulderPlace(x, y), (await service.AddAsync(w.SectionId, Red6A with { Place = At(x, y) })).Place);
        }

        // On the mats still, but no longer in the section.
        await RefusedAsync(h, w, At(5, 8));
    }

    [Fact]
    public async Task ASectionThatIsNotDrawn_AndADraftNeverPublished_TakeNoPlace()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var maps = GymMapKit.MapsAs(h, w.Moderator);
        await maps.SaveDraftAsync(w.GymId, GymMapKit.Map(GymMapKit.Section(w.SectionId)), 0);
        await RefusedAsync(h, w, At(2, 2));

        await GymMapKit.PublishAsync(h, w.Moderator, w.GymId, GymMapKit.Map(new GymMapSection(w.SectionId, null, null)));
        await RefusedAsync(h, w, At(2, 2));
    }

    [Fact]
    public async Task OnlyThePublishedMapCounts_NotTheDraft()
    {
        using var h = new WallTestHarness();
        var w = await PublishedAsync(h);
        var maps = GymMapKit.MapsAs(h, w.Moderator);
        await maps.SaveDraftAsync(w.GymId, GymMapKit.Map(GymMapKit.Section(w.SectionId, x: 10)), (await maps.DraftAsync(w.GymId)).Revision);

        await RefusedAsync(h, w, At(12, 2));

        Assert.NotNull((await BouldersAs(h, w.Moderator).AddAsync(w.SectionId, Red6A with { Place = At(2, 2) })).Place);
    }

    [Fact]
    public async Task WhoMayAdd_MaySetAPlace_AndNobodyElse()
    {
        using var h = new WallTestHarness();
        var w = await PublishedAsync(h);
        var (climber, barred) = (await GymKit.AccountAsync(h, "climber"), await GymKit.AccountAsync(h, "barred"));
        await using (var db = h.CreateContext())
        {
            await db.Gyms.Where(g => g.Id == w.GymId).ExecuteUpdateAsync(s => s.SetProperty(g => g.ClimbersAddBoulders, true));
            db.GymBars.Add(new GymBar { GymId = w.GymId, UserId = barred.Id, BarredById = w.Owner.Id });
            await db.SaveChangesAsync();
        }

        var input = Red6A with { Place = At(2, 2) };
        var own = await BouldersAs(h, climber).AddAsync(w.SectionId, input);
        Assert.NotNull(own.Place);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => BouldersAs(h, barred).AddAsync(w.SectionId, input));
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        await Assert.ThrowsAsync<KioskRestrictedException>(() => BouldersAs(h, climber, kiosk).EditAsync(own.Id, input));

        await GymKit.HideAsync(h, w.GymId);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => BouldersAs(h, climber).AddAsync(w.SectionId, input));
    }

    [Fact]
    public async Task OnTheMap_ClimbersReadWhatStandsThere_AndTheRecordNamesNobody()
    {
        using var h = new WallTestHarness();
        var w = await PublishedAsync(h);
        var (climber, author) = (await GymKit.AccountAsync(h, "climber"), await GymKit.AccountAsync(h, "author"));
        var service = BouldersAs(h, w.Moderator);
        var day = DateOnly.FromDateTime(DateTime.UtcNow);
        var older = await service.AddAsync(w.SectionId, Red6A with { SetOn = day.AddDays(-2), Place = At(2, 3) });
        var newer = await service.AddAsync(w.SectionId, Red6A with { SetOn = day });
        var gone = await service.AddAsync(w.SectionId, Red6A);
        await service.ArchiveAsync(gone.Id);
        await TakeDownAsync(h, w.BoulderId, author.Id);
        var closed = await SectionKit.SectionsAs(h, w.Moderator).AddAsync(w.GymId, "Closed");
        await service.AddAsync(closed.Id, Red6A);
        await SectionKit.SectionsAs(h, w.Moderator).SetArchivedAsync(closed.Id, true);

        var read = await BouldersAs(h, climber).OnMapAsync(w.GymId);

        Assert.Equal([newer.Id, older.Id], read.Select(b => b.Id));
        Assert.Equal((w.SectionId, "Red", "6A", "red", new SectionBoulderPlace(2, 3)), (read[1].SectionId, read[1].Name, read[1].Grade, read[1].HoldColor, read[1].Place));
        Assert.Null(read[0].Place);
        foreach (var who in new[] { author, w.Moderator, w.Owner })
        {
            Assert.Contains(await BouldersAs(h, who).OnMapAsync(w.GymId), b => b.Id == w.BoulderId);
        }

        Assert.Equal(
            ["Best", "Grade", "HoldColor", "Id", "Level", "MyBest", "Name", "Place", "SectionId", "SetOn", "Tags"],
            typeof(GymMapBoulder).GetProperties().Select(p => p.Name).Order());
    }

    [Fact]
    public async Task OnTheMap_EachReaderHasTheirOwnBestResult()
    {
        using var h = new WallTestHarness();
        var w = await PublishedAsync(h);
        var (climber, other) = (await GymKit.AccountAsync(h, "climber"), await GymKit.AccountAsync(h, "other"));
        var service = BouldersAs(h, w.Moderator);
        var (flashed, sent, tried, untouched) = (
            await service.AddAsync(w.SectionId, Red6A), await service.AddAsync(w.SectionId, Red6A),
            await service.AddAsync(w.SectionId, Red6A), await service.AddAsync(w.SectionId, Red6A));
        await using (var db = h.CreateContext())
        {
            Attempt Log(Guid boulder, User who, AttemptType type) => new() { BoulderId = boulder, UserId = who.Id, Type = type };
            db.Attempts.AddRange(
                Log(flashed.Id, climber, AttemptType.Send), Log(flashed.Id, climber, AttemptType.Flash), Log(flashed.Id, climber, AttemptType.Attempt),
                Log(sent.Id, climber, AttemptType.Attempt), Log(sent.Id, climber, AttemptType.Send), Log(tried.Id, climber, AttemptType.Attempt),
                Log(untouched.Id, other, AttemptType.Flash));
            await db.SaveChangesAsync();
        }

        var read = (await BouldersAs(h, climber).OnMapAsync(w.GymId)).ToDictionary(b => b.Id, b => b.Best);

        Assert.Equal(
            [AttemptType.Flash, AttemptType.Send, AttemptType.Attempt, null],
            new[] { flashed, sent, tried, untouched }.Select(b => read[b.Id]));
        Assert.All(await BouldersAs(h, w.Owner).OnMapAsync(w.GymId), b => Assert.Null(b.Best));
    }

    [Theory]
    [InlineData(AttemptType.Flash, 2)]
    [InlineData(AttemptType.Send, 1)]
    [InlineData(AttemptType.Attempt, 0)]
    [InlineData(null, 0)]
    public void ADot_HasACheckForASend_AndTwoForAFlash(AttemptType? best, int checks) =>
        Assert.Equal(checks, Blocwerk.Web.Components.Pages.Gyms.SectionDot.ChecksOf(best));

    [Fact]
    public async Task OnTheMap_AHiddenGym_ATablet_AndASuspendedAccount_ReadNothing()
    {
        using var h = new WallTestHarness();
        var w = await PublishedAsync(h);
        var (climber, suspended) = (await GymKit.AccountAsync(h, "climber"), await GymKit.AccountAsync(h, "suspended"));
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == suspended.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SuspendedAt, DateTimeOffset.UtcNow));
        }

        Assert.NotEmpty(await BouldersAs(h, climber).OnMapAsync(w.GymId));
        Assert.Empty(await BouldersAs(h, suspended).OnMapAsync(w.GymId));
        Assert.Empty(await BouldersAs(h, w.Owner, kiosk).OnMapAsync(w.GymId));

        await GymKit.HideAsync(h, w.GymId);
        Assert.Empty(await BouldersAs(h, climber).OnMapAsync(w.GymId));
        Assert.NotEmpty(await BouldersAs(h, w.Moderator).OnMapAsync(w.GymId));
    }

    [Theory]
    [InlineData(2, 2, true)]
    [InlineData(5, 2, false)]
    [InlineData(2, 5, true)]
    [InlineData(9, 9, false)]
    public void AShape_HasAnInside_AlsoWithACornerCutOut(double x, double y, bool inside)
    {
        GymMapPoint[] ell = [new(1, 1), new(4, 1), new(4, 4), new(7, 4), new(7, 7), new(1, 7)];

        Assert.Equal(inside, GymMapShape.Contains(ell, x, y));
        Assert.False(GymMapShape.Contains(null, x, y));
    }

    /// <summary>The kit's gym with its section drawn on the published map as the square from 1,1 to 5,5.</summary>
    internal static async Task<SectionWorld> PublishedAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        await GymMapKit.PublishAsync(h, w.Moderator, w.GymId, GymMapKit.Map(GymMapKit.Section(w.SectionId)));
        return w;
    }

    private static SectionBoulderPlaceChange At(double x, double y) => new(new SectionBoulderPlace(x, y));

    private static async Task RefusedAsync(WallTestHarness h, SectionWorld w, SectionBoulderPlaceChange place)
    {
        var service = BouldersAs(h, w.Moderator);
        var refused = await Assert.ThrowsAsync<UserFacingException>(() => service.AddAsync(w.SectionId, Red6A with { Place = place }));
        Assert.Equal(SectionBoulderService.PlaceMessage, refused.Message);
        await Assert.ThrowsAsync<UserFacingException>(() => service.EditAsync(w.BoulderId, Red6A with { Place = place }));
    }

    private static async Task TakeDownAsync(WallTestHarness h, Guid boulderId, Guid authorId)
    {
        await using var db = h.CreateContext();
        await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == boulderId).ExecuteUpdateAsync(s => s
            .SetProperty(b => b.CreatedByUserId, authorId).SetProperty(b => b.TakenDown, BoulderTakeDown.ByGym));
    }
}
