// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A climb logged by grade in no gym: it says so itself, is the caller's own, and is no climb of a deleted gym.</summary>
public sealed class GradeAscentTests
{
    [Fact]
    public async Task AClimbWithoutAGym_SaysSo_AndIsListedAndDeletedApartFromThoseOfADeletedGym()
    {
        using var h = new WallTestHarness();
        var (sam, kim) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"));
        var ((gone, _), (stays, _)) = (await GymKit.GymAsync(h, "Gone"), await GymKit.GymAsync(h, "Stays"));
        var ascents = GymKit.AscentsAs(h, sam);
        var free = await ascents.LogAsync(null, "6C", AttemptType.Send);
        var orphan = await ascents.LogAsync(gone, "6B", AttemptType.Send);
        var inGym = await ascents.LogAsync(stays, "6C", AttemptType.Send);
        await GymKit.DeleteAsync(h, gone);

        Assert.Equal(((Guid?)null, true, "6C"), (free.GymId, free.WithoutGym, free.Grade));
        Assert.False(inGym.WithoutGym);
        Assert.Equal(free.Id, Assert.Single((await ascents.ListWithoutGymAsync(0, 20)).Ascents).Id);
        Assert.Equal(3, (await ascents.ListMineAsync(null, 0, 20)).Ascents.Count);
        Assert.Empty((await GymKit.AscentsAs(h, kim).ListWithoutGymAsync(0, 20)).Ascents);

        Assert.False(await GymKit.AscentsAs(h, kim).DeleteWithoutGymAsync(free.Id));
        Assert.False(await ascents.DeleteWithoutGymAsync(orphan.Id));
        Assert.False(await ascents.DeleteWithoutGymAsync(inGym.Id));
        Assert.True(await ascents.DeleteWithoutGymAsync(free.Id));
        Assert.Equal(2, (await ascents.ListMineAsync(null, 0, 20)).Ascents.Count);
    }

    [Fact]
    public async Task TheDatabase_RefusesAClimbWithoutAGymThatNamesOne()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h);

        await using var db = h.CreateContext();
        db.GymAscents.Add(new GymAscent { UserId = sam.Id, GymId = gymId, WithoutGym = true, Grade = "6A", Type = AttemptType.Send });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task AReplayKey_AnswersItsClimb_AndBelongsToNoGymOrToOne()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var ((gone, _), (stays, _)) = (await GymKit.GymAsync(h, "Gone"), await GymKit.GymAsync(h, "Stays"));
        var ascents = GymKit.AscentsAs(h, sam);
        var (freeKey, orphanKey, gymKey) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var free = await ascents.LogAsync(null, "6B", AttemptType.Send, clientRequestId: freeKey);
        await ascents.LogAsync(gone, "6B", AttemptType.Send, clientRequestId: orphanKey);
        await ascents.LogAsync(stays, "6B", AttemptType.Send, clientRequestId: gymKey);
        await GymKit.DeleteAsync(h, gone);

        Assert.Equal(free.Id, (await ascents.LogAsync(null, "6B", AttemptType.Send, clientRequestId: freeKey)).Id);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ascents.LogAsync(stays, "6B", AttemptType.Send, clientRequestId: freeKey));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ascents.LogAsync(null, "6B", AttemptType.Send, clientRequestId: gymKey));

        // The climb of the deleted gym has no gym either, and is still none logged without one.
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ascents.LogAsync(null, "6B", AttemptType.Send, clientRequestId: orphanKey));
        Assert.Equal(3, (await ascents.ListMineAsync(null, 0, 20)).Ascents.Count);
    }

    [Fact]
    public async Task ASuspendedDeletedOrSignedOutCaller_AndAKiosk_AreRefused()
    {
        using var h = new WallTestHarness();
        var (sam, suspended, deleted) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "suspended", suspended: true), await GymKit.AccountAsync(h, "deleted"));
        var climb = await GymKit.AscentsAs(h, deleted).LogAsync(null, "6B", AttemptType.Send);
        deleted.DeletedAt = DateTimeOffset.UtcNow;
        var signedOut = Substitute.For<ICurrentUserService>();
        signedOut.GetCurrentUserAsync().Returns<User>(_ => throw new UnauthorizedAccessException("Not signed in"));
        var nobody = new GymAscentService(h.DbContextFactory, signedOut, Microsoft.Extensions.Logging.Abstractions.NullLogger<GymAscentService>.Instance);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);

        foreach (var refused in new[] { GymKit.AscentsAs(h, suspended), GymKit.AscentsAs(h, deleted), nobody })
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => refused.LogAsync(null, "6B", AttemptType.Send));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => refused.ListWithoutGymAsync(0, 20));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => refused.DeleteWithoutGymAsync(climb.Id));
        }

        await Assert.ThrowsAsync<KioskRestrictedException>(() => GymKit.AscentsAs(h, sam, kiosk).LogAsync(null, "6B", AttemptType.Send));
        await using var db = h.CreateContext();
        Assert.Equal(climb.Id, (await db.GymAscents.SingleAsync()).Id);
    }

    [Fact]
    public async Task TheDeviceRoutes_LogListAndDeleteMyClimbsWithoutAGym()
    {
        using var h = new WallTestHarness();
        var (sam, kim) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"));
        var (gymId, _) = await GymKit.GymAsync(h);
        var api = new MeGradeAscentsController(GymKit.AscentsAs(h, sam));
        var body = new DeviceGymAscentRequest { Grade = "6B", Type = "flash", ClientRequestId = Guid.NewGuid() };
        var inGym = await GymKit.AscentsAs(h, sam).LogAsync(gymId, "6A", AttemptType.Send);

        var logged = Ok<DeviceGymAscent>(await api.Log(body, default));
        Assert.Equal(logged, Ok<DeviceGymAscent>(await api.Log(body, default)));
        Assert.Equal(("6B", "Flash", (Guid?)null, true), (logged.Grade, logged.Type, logged.GymId, logged.WithoutGym));
        var listed = System.Text.Json.JsonSerializer.Serialize(Assert.IsType<OkObjectResult>(await api.List(ct: default)).Value);
        Assert.Contains(logged.Id.ToString(), listed);
        Assert.DoesNotContain(inGym.Id.ToString(), listed);

        Refused(await api.Log(new DeviceGymAscentRequest { Grade = "6B", Type = "2" }, default), 400, GymAnswers.TypeMessage);
        Refused(await api.Log(null, default), 400);
        Refused(await api.Log(new DeviceGymAscentRequest { Grade = "hard", Type = "Send" }, default), 400, GymAscentService.GradeMessage);
        Refused(await api.Log(new DeviceGymAscentRequest { Grade = "6B", Type = "Send", SessionId = Guid.NewGuid() }, default), 404, GymAscentService.SessionMessage);
        Refused(await api.Delete(inGym.Id, default), 404);
        Refused(await new MeGradeAscentsController(GymKit.AscentsAs(h, kim)).Delete(logged.Id, default), 404);
        Assert.IsType<NoContentResult>(await api.Delete(logged.Id, default));
    }

    private static T Ok<T>(IActionResult result) => Assert.IsAssignableFrom<T>(Assert.IsType<OkObjectResult>(result).Value);

    private static void Refused(IActionResult result, int status, string? message = null)
    {
        var refused = Assert.IsType<ObjectResult>(result);
        Assert.Equal(status, refused.StatusCode);
        var error = Assert.IsType<ApiErrorResponse>(refused.Value);
        Assert.True(message is null || message == error.Message, error.Message);
    }
}
