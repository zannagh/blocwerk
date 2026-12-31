// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// A change that was under way when the gym was deleted is refused and writes nothing: the delete runs between the
/// writer's first reads and its write.
/// </summary>
public sealed class GymRemovalRaceTests
{
    [Theory]
    [InlineData("rename the gym")]
    [InlineData("show the gym")]
    [InlineData("edit a boulder")]
    [InlineData("add a boulder")]
    [InlineData("approve a claim")]
    [InlineData("rename a section")]
    [InlineData("archive a section")]
    [InlineData("climbers add boulders")]
    public async Task TheChange_IsRefused_AndTheGymStaysAsDeleted(string change)
    {
        using var h = new WallTestHarness();
        var w = await RemovedGymWorld.CreateAsync(h);
        var claimer = await GymKit.AccountAsync(h, "claimer");
        var claim = new GymClaim { GymId = w.Gym.GymId, UserId = claimer.Id, Relation = GymRelation.Staff, Reason = "It is mine" };
        await using (var db = h.CreateContext())
        {
            db.GymClaims.Add(claim);
            await db.SaveChangesAsync();
        }

        if (change != "add a boulder")
        {
            await GymKit.ServiceAs(h, w.Admin).SetHiddenAsync(w.Gym.GymId, true);
        }

        var write = Change(h, w, change, claim.Id);
        var midWrite = new MidWrite();
        string? deleted = null;
        h.DbContextFactory.Interceptors = [.. h.DbContextFactory.Interceptors, midWrite];
        midWrite.Arm(async () =>
        {
            await w.RemoveAsync(h);
            deleted = await RowsAsync(h);
        });

        var refusal = await Record.ExceptionAsync(write);

        Assert.True(midWrite.Ran, "The delete never ran");
        Assert.True(refusal is UnauthorizedAccessException or InvalidOperationException or Services.UserFacingException, refusal?.ToString() ?? "Not refused");
        Assert.Equal(deleted, await RowsAsync(h));
    }

    private static Func<Task> Change(WallTestHarness h, RemovedGymWorld w, string change, Guid claimId)
    {
        var (gym, owner, moderator) = (w.Gym.GymId, w.Gym.Owner, w.Gym.Moderator);
        var input = new SectionBoulderInput("6C", "Red", "Renamed");
        return change switch
        {
            "rename the gym" => () => GymKit.ServiceAs(h, owner).UpdateAsync(gym, GymKit.Draft with { Name = "Back again" }),
            "show the gym" => () => GymKit.ServiceAs(h, w.Admin).SetHiddenAsync(gym, false),
            "edit a boulder" => () => SectionBoulderServiceTests.BouldersAs(h, moderator).EditAsync(w.Gym.BoulderId, input),
            "add a boulder" => () => SectionBoulderServiceTests.BouldersAs(h, moderator).AddAsync(w.Gym.SectionId, input),
            "approve a claim" => () => ClaimsAs(h, w.Admin).ApproveAsync(claimId),
            "rename a section" => () => SectionKit.SectionsAs(h, owner).RenameAsync(w.Gym.SectionId, "Back again"),
            "archive a section" => () => SectionKit.SectionsAs(h, owner).SetArchivedAsync(w.Gym.SectionId, true),
            _ => () => GymKit.ServiceAs(h, owner).SetClimbersAddBouldersAsync(gym, true),
        };
    }

    private static GymClaimService ClaimsAs(WallTestHarness h, User who)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new GymClaimService(h.DbContextFactory, current, GymKit.HandOversAs(h, who), NullLogger<GymClaimService>.Instance);
    }

    private static async Task<string> RowsAsync(WallTestHarness h) => await RemovedGymRows.ReadAsync(h);
}
