// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.Activities;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using static Blocwerk.Core.Tests.ActivityDeletionScenario;

namespace Blocwerk.Core.Tests;

/// <summary>Deleting a whole activity: its owner only, everything logged in it, and nothing else.</summary>
public sealed class ActivityDeletionTests
{
    private static readonly int[] OneOfEach = [1, 1, 1, 1, 1, 1, 1];

    [Fact]
    public async Task TheOwner_DeletesEverythingLoggedInIt_AndNothingElse()
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var other = await MeProfileControllerTests.AddUserAsync(h, "other@test");
        var doomed = await FullActivityAsync(h, h.Owner.Id, boulder);
        var kept = await FullActivityAsync(h, h.Owner.Id, boulder);
        await FullActivityAsync(h, other.Id, boulder);

        Assert.True(await Service(h, h.Owner).DeleteAsync(doomed));

        Assert.Equal(OneOfEach, await RowsOfAsync(h, h.Owner.Id));
        Assert.Equal(OneOfEach, await RowsOfAsync(h, other.Id));
        await using var db = h.CreateContext();
        Assert.Equal(kept, (await db.Activities.SingleAsync(a => a.UserId == h.Owner.Id)).Id);

        // Nothing is left detached for the backfill to group into a new activity.
        Assert.False(await db.Attempts.AnyAsync(a => a.ActivityId == null));
        Assert.False(await db.HangboardSessions.AnyAsync(a => a.ActivityId == null));
        Assert.False(await db.PullupSessions.AnyAsync(a => a.ActivityId == null));
        Assert.False(await db.ClimbingSessions.AnyAsync(a => a.ActivityId == null));
        Assert.False(await db.ExternalAscents.AnyAsync(a => a.ActivityId == null));
        Assert.Equal($"tick-{doomed:N}", (await db.DeletedExternalAscents.SingleAsync()).ExternalId);
    }

    [Fact]
    public async Task TheBouldersCounts_AndTheUsersDevices_HearOfIt()
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var doomed = await FullActivityAsync(h, h.Owner.Id, boulder);
        var before = (await FeedBulkKit.RowsAsync(h)).Count;
        var service = new ActivityDeletionService(
            new FeedDbContextFactory(h, new RecordingFeedSignal()),
            MeProfileControllerTests.RealCurrentUser(h, h.Owner),
            NullLogger<ActivityDeletionService>.Instance);

        Assert.True(await service.DeleteAsync(doomed));

        var kinds = (await FeedBulkKit.RowsAsync(h)).Skip(before).Select(r => r.Kind).ToList();
        Assert.Contains(FeedKinds.BoulderStats, kinds);
        Assert.Contains(FeedKinds.TickMine, kinds);
        Assert.Contains(FeedKinds.ActivityRemoved, kinds);
        Assert.Contains(FeedKinds.TicksResync, kinds);
    }

    [Fact]
    public async Task SomeoneElsesActivity_OrNone_IsNotDeleted()
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var other = await MeProfileControllerTests.AddUserAsync(h, "other@test");
        var theirs = await FullActivityAsync(h, other.Id, boulder);

        // The wall's owner is no exception.
        Assert.False(await Service(h, h.Owner).DeleteAsync(theirs));
        Assert.False(await Service(h, h.Owner).DeleteAsync(Guid.NewGuid()));
        Assert.Equal(OneOfEach, await RowsOfAsync(h, other.Id));
    }

    [Fact]
    public async Task AGuestOfTheWall_CannotDeleteWhatTheyClimbedThere_AndNothingGoes()
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var guest = await MeProfileControllerTests.AddUserAsync(h, "guest@test");
        var activity = await FullActivityAsync(h, guest.Id, boulder);
        await using (var db = h.CreateContext())
        {
            db.WallMembers.Add(new WallMember { WallId = h.WallId, UserId = guest.Id, Role = WallRole.Guest });
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<GuestReadOnlyException>(() => Service(h, guest).DeleteAsync(activity));
        var answer = await new MeActivityDeletionController(Service(h, guest)).Delete(activity, default);
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(answer).StatusCode);
        Assert.Equal(OneOfEach, await RowsOfAsync(h, guest.Id));
    }

    [Fact]
    public async Task AKiosk_IsRefused()
    {
        using var h = new WallTestHarness();
        var doomed = await FullActivityAsync(h, h.Owner.Id, await BoulderAsync(h));
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        var service = new ActivityDeletionService(
            h.DbContextFactory, MeProfileControllerTests.RealCurrentUser(h, h.Owner), NullLogger<ActivityDeletionService>.Instance, kiosk);

        Assert.False(await service.DeleteAsync(doomed));
        Assert.Equal(OneOfEach, await RowsOfAsync(h, h.Owner.Id));
    }

    [Fact]
    public async Task TheRoute_Answers204Once_Then404_And404ForSomeoneElses()
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var other = await MeProfileControllerTests.AddUserAsync(h, "other@test");
        var mine = await FullActivityAsync(h, h.Owner.Id, boulder);
        var theirs = await FullActivityAsync(h, other.Id, boulder);
        var controller = new MeActivityDeletionController(Service(h, h.Owner))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };

        Assert.IsType<NoContentResult>(await controller.Delete(mine, default));
        var again = Assert.IsType<NotFoundObjectResult>(await controller.Delete(mine, default));
        var foreign = Assert.IsType<NotFoundObjectResult>(await controller.Delete(theirs, default));
        Assert.Equal(again.Value, foreign.Value);
    }
}
