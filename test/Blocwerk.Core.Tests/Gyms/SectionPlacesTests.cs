// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What the place of somebody's own climbs in a gym's section is called in their activities, and when it stays unnamed.</summary>
public class SectionPlacesTests
{
    private const string Named = "Blockhaus, Cave";
    private const string Unnamed = "another wall";

    [Fact]
    public async Task AClimbInASection_NamesTheGymAndTheSection_AlsoWhenItIsClosed()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        await new ClimberKit(h, climber).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        Assert.Equal((Named, Named), await PlacesAsync(h.DbContextFactory, h, climber));

        await SectionKit.SectionsAs(h, w.Moderator).SetArchivedAsync(w.SectionId, true);
        Assert.Equal((Named, Named), await PlacesAsync(h.DbContextFactory, h, climber));
    }

    [Fact]
    public async Task SeveralSections_NameTheGym_AndAWallClimbedTheSameDay_NamesTheWall()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var w = await SectionKit.WorldAsync(h);
        var slab = await SectionKit.SectionsAs(h, w.Moderator).AddAsync(w.GymId, "Slab");
        var (second, onWall) = (Guid.NewGuid(), Guid.NewGuid());
        await using (var db = h.CreateContext())
        {
            db.Boulders.Add(new Boulder { Id = second, WallId = slab.Id, Name = "Red", CreatedByUserId = w.Moderator.Id });
            db.Boulders.Add(new Boulder { Id = onWall, WallId = h.WallId, Name = "Home", CreatedByUserId = h.Owner.Id });
            await db.SaveChangesAsync();
        }

        var attempts = new ClimberKit(h, h.Owner).Attempts;
        await attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        await attempts.LogAttemptAsync(second, AttemptType.Send);
        Assert.Equal(("Blockhaus", "Blockhaus"), await PlacesAsync(h.DbContextFactory, h, h.Owner));

        await attempts.LogAttemptAsync(onWall, AttemptType.Send);
        await using var after = h.CreateContext();
        var wall = await after.Walls.IgnoreQueryFilters().Where(x => x.Id == h.WallId).Select(x => x.Name).SingleAsync();
        Assert.Equal((wall, wall), await PlacesAsync(h.DbContextFactory, h, h.Owner));
    }

    [Fact]
    public async Task TwoGymsOnOneDay_AreBothNamed_AndAHiddenOneIsLeftOut()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        var moderator = await GymKit.AccountAsync(h, "second moderator");
        var (otherGym, _) = await GymKit.GymAsync(h, "Arena", (moderator, GymRole.Moderator));
        var roof = await SectionKit.SectionsAs(h, moderator).AddAsync(otherGym, "Roof");
        var boulder = new Boulder { WallId = roof.Id, Name = "Green", CreatedByUserId = moderator.Id };
        await using (var db = h.CreateContext())
        {
            db.Boulders.Add(boulder);
            await db.SaveChangesAsync();
        }

        var attempts = new ClimberKit(h, climber).Attempts;
        await attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        await attempts.LogAttemptAsync(boulder.Id, AttemptType.Send);
        Assert.Equal(($"Arena, Roof and {Named}", $"Arena, Roof and {Named}"), await PlacesAsync(h.DbContextFactory, h, climber));

        await GymKit.ServiceAs(h, await GymKit.AccountAsync(h, "root", appAdmin: true)).SetHiddenAsync(otherGym, true);
        Assert.Equal((Named, Named), await PlacesAsync(h.DbContextFactory, h, climber));
    }

    [Fact]
    public async Task AHiddenGym_IsNamedToItsTeamOnly()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        foreach (var who in new[] { climber, w.Moderator })
        {
            await new ClimberKit(h, who).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        }

        await GymKit.ServiceAs(h, await GymKit.AccountAsync(h, "root", appAdmin: true)).SetHiddenAsync(w.GymId, true);

        Assert.Equal((Unnamed, Unnamed), await PlacesAsync(h.DbContextFactory, h, climber));
        Assert.Equal((Named, Named), await PlacesAsync(h.DbContextFactory, h, w.Moderator));
    }

    [Fact]
    public async Task ClimbsByGrade_NameTheirGym_AloneAndBesideASection() => await ByGradeAsync(new WallTestHarness());

    /// <summary>Climbs by grade name their gym; also run on PostgreSQL, which translates the read.</summary>
    internal static async Task ByGradeAsync(WallTestHarness harness)
    {
        using var h = harness;
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");

        await GymKit.AscentsAs(h, climber).LogAsync(w.GymId, "6B", AttemptType.Send);
        Assert.Equal(("Blockhaus", "Blockhaus"), await PlacesAsync(h.DbContextFactory, h, climber));

        // Not everything was in the section, so it is not named.
        await new ClimberKit(h, climber).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        Assert.Equal(("Blockhaus", "Blockhaus"), await PlacesAsync(h.DbContextFactory, h, climber));
    }

    [Fact]
    public async Task ClimbsByGrade_InNoGym_OrInAHiddenOne_HaveNoPlace()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (free, climber) = (await GymKit.AccountAsync(h, "free"), await GymKit.AccountAsync(h, "climber"));
        await GymKit.AscentsAs(h, free).LogAsync(null, "6B", AttemptType.Send);
        await GymKit.AscentsAs(h, climber).LogAsync(w.GymId, "6B", AttemptType.Send);
        await GymKit.HideAsync(h, w.GymId);

        Assert.Equal((null, null), await PlacesAsync(h.DbContextFactory, h, free));
        Assert.Equal((null, null), await PlacesAsync(h.DbContextFactory, h, climber));
    }

    [Fact]
    public async Task AWallTablet_NamesNoSection()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        await new ClimberKit(h, climber).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        var tablet = Substitute.For<IDbContextFactory<BlocwerkDbContext>>();
        tablet.CreateDbContextAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            var db = h.CreateContext();
            db.KioskWallId = h.WallId;
            return db;
        });

        Assert.Equal((Unnamed, Unnamed), await PlacesAsync(tablet, h, climber));
    }

    // In the list and on the activity's own page.
    private static async Task<(string? List, string? Page)> PlacesAsync(IDbContextFactory<BlocwerkDbContext> contexts, WallTestHarness h, User who)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        var service = new ProgressionService(contexts, current, h.WallService, NullLogger<ProgressionService>.Instance);
        var row = Assert.Single(await service.GetActivitiesAsync());
        return (row.WallName, (await service.GetActivityAsync(row.Id))!.WallName);
    }
}
