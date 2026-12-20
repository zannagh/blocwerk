// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Activities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Who may not log by grade, what a climb's time may be, how far the pages go, and that a climb goes with its activity.</summary>
public sealed class GymAscentGuardTests
{
    [Fact]
    public async Task ASuspendedOrDeletedAccount_NeitherLogsNorReadsNorDeletes()
    {
        using var h = new WallTestHarness();
        var (suspended, deleted) = (await GymKit.AccountAsync(h, "suspended", suspended: true), await GymKit.AccountAsync(h, "deleted"));
        var (gymId, _) = await GymKit.GymAsync(h);
        var climb = await GymKit.AscentsAs(h, deleted).LogAsync(gymId, "6B", AttemptType.Send);
        deleted.DeletedAt = DateTimeOffset.UtcNow;

        foreach (var who in new[] { suspended, deleted })
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.AscentsAs(h, who).LogAsync(gymId, "6B", AttemptType.Send));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.AscentsAs(h, who).ListMineAsync(gymId, 0, 20));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.AscentsAs(h, who).DeleteMineAsync(gymId, climb.Id));
        }

        await using var db = h.CreateContext();
        Assert.Equal(climb.Id, (await db.GymAscents.SingleAsync()).Id);
    }

    [Fact]
    public async Task AKiosk_NeitherLogsNorDeletes()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h);
        var climb = await GymKit.AscentsAs(h, sam).LogAsync(gymId, "6B", AttemptType.Send);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);

        await Assert.ThrowsAsync<KioskRestrictedException>(() => GymKit.AscentsAs(h, sam, kiosk).LogAsync(gymId, "6B", AttemptType.Send));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => GymKit.AscentsAs(h, sam, kiosk).DeleteMineAsync(gymId, climb.Id));

        Assert.Equal(climb.Id, Assert.Single((await GymKit.AscentsAs(h, sam).ListMineAsync(gymId, 0, 20)).Ascents).Id);
    }

    [Fact]
    public async Task AClimbsTime_IsNotInTheFuture_BeyondAPhonesClock()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h);

        var refused = await Assert.ThrowsAsync<UserFacingException>(
            () => GymKit.AscentsAs(h, sam).LogAsync(gymId, "6B", AttemptType.Send, DateTimeOffset.UtcNow.AddMinutes(10)));
        await GymKit.AscentsAs(h, sam).LogAsync(gymId, "6B", AttemptType.Send, DateTimeOffset.UtcNow.AddMinutes(3));
        await GymKit.AscentsAs(h, sam).LogAsync(gymId, "6B", AttemptType.Send, DateTimeOffset.UtcNow.AddYears(-2));

        Assert.Equal(GymAscentService.FutureMessage, refused.Message);
        Assert.Equal(2, (await GymKit.AscentsAs(h, sam).ListMineAsync(gymId, 0, 20)).Ascents.Count);
    }

    [Fact]
    public async Task APage_HoldsAtMostFifty_AndTheTwentiethIsTheLast()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h);
        var noon = new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
        await using (var db = h.CreateContext())
        {
            db.GymAscents.AddRange(Enumerable.Range(0, GymService.MaxPageSize + 5).Select(i => new Entities.GymAscent
            {
                UserId = sam.Id, GymId = gymId, Grade = "6A", Type = AttemptType.Send, LoggedAt = noon.AddSeconds(-i),
            }));
            await db.SaveChangesAsync();
        }

        var wide = await GymKit.AscentsAs(h, sam).ListMineAsync(gymId, 0, 500);
        var far = await GymKit.AscentsAs(h, sam).ListMineAsync(gymId, 999, 1);

        Assert.Equal((GymService.MaxPageSize, 1), (wide.Ascents.Count, wide.NextPage));
        Assert.Equal((noon.AddSeconds(-GymService.MaxPage), null), (Assert.Single(far.Ascents).LoggedAt, far.NextPage));
    }

    [Fact]
    public async Task DeletingAnActivity_DeletesTheClimbsLoggedByGradeInIt()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h);
        var noon = new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
        var doomed = await GymKit.AscentsAs(h, sam).LogAsync(gymId, "6B", AttemptType.Send, noon);
        var kept = await GymKit.AscentsAs(h, sam).LogAsync(gymId, "6B", AttemptType.Send, noon.AddDays(1));
        h.ActingUser = sam;

        Assert.True(await new ActivityDeletionService(h.DbContextFactory, h.CurrentUser, NullLogger<ActivityDeletionService>.Instance)
            .DeleteAsync(doomed.ActivityId!.Value));

        await using var db = h.CreateContext();
        Assert.Equal(kept.Id, (await db.GymAscents.SingleAsync()).Id);
        Assert.Equal(kept.ActivityId, (await db.Activities.SingleAsync()).Id);
    }
}
