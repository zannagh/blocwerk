// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Controllers;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.Gyms.DeviceSectionBoulderKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary><c>/api/v1/gyms/{g}/boulders/{b}</c> and what hangs off it: who reads what, and under which names.</summary>
public sealed class DeviceSectionBoulderReadTests
{
    [Fact]
    public async Task SomebodyOnNoWallAndInNoGym_ReadsTheBoulder_WithTheirOwnLogsAndStars_AndNobodyElses()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (sam, other) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "other"));
        var (mine, theirs) = (new DeviceSectionBoulderKit(h, sam), new DeviceSectionBoulderKit(h, other));
        var log = await mine.Climber.Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        await mine.Climber.Feedback.SetRatingAsync(w.BoulderId, 4);
        await theirs.Climber.Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Flash);
        await theirs.Climber.Feedback.SetRatingAsync(w.BoulderId, 2);

        var read = Ok<DeviceSectionBoulderPage>(await mine.GetAsync(w));

        Assert.Equal(("Blockhaus", "Cave", "Red one", false, false), (read.GymName, read.SectionName, read.Name, read.IsSectionClosed, read.IsArchived));
        Assert.Equal((null, false, true, false, "MadeUp"), (read.AddedBy, read.AddedByMe, read.MayTakePart, read.MayModerate, read.ShownAs));
        Assert.Equal(new DeviceSectionRating(3, 2, 4), read.Rating);
        var own = Assert.Single(read.Logs);
        Assert.Equal((log.Id, "Send"), (own.Id, own.Type));
        var sent = JsonSerializer.Serialize(read, JsonSerializerOptions.Web);
        Assert.All(
            new[] { "moderator", "other", w.Moderator.Id.ToString(), other.Id.ToString() },
            told => Assert.DoesNotContain(told, sent, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task TheGymsPeople_MayModerate_AndSeeNobodyElsesLogs()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await new ClimberKit(h, await GymKit.AccountAsync(h, "sam")).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);

        var read = Ok<DeviceSectionBoulderPage>(await new DeviceSectionBoulderKit(h, w.Owner).GetAsync(w));

        Assert.True(read.MayModerate);
        Assert.Empty(read.Logs);
    }

    [Fact]
    public async Task Comments_CarryAnAccountOnlyForTheCallersOwn_AndNobodysRealNameWhoDoesNotShare()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);

        // Parts of no invented name: "Anna" is in Sanna and "Berg" in Flashberg.
        var dorothea = await GymSectionNamesTests.PersonAsync(h, "Dorothea Quast");
        var named = await GymSectionNamesTests.PersonAsync(h, "Nora Named", shares: true);
        var sam = await GymKit.AccountAsync(h, "sam");
        await new ClimberKit(h, dorothea).Comments.AddCommentAsync(w.BoulderId, "one");
        await new ClimberKit(h, named).Comments.AddCommentAsync(w.BoulderId, "two");
        var mine = new DeviceSectionBoulderKit(h, sam);
        await mine.Climber.Comments.AddCommentAsync(w.BoulderId, "three");

        var read = Ok<DeviceSectionComments>(await mine.CommentsAsync(w));

        Assert.Equal((3, 3), (read.Total, read.Comments.Count));
        Assert.Equal(new Guid?[] { sam.Id, null, null }, read.Comments.Select(c => c.Author.Id));
        Assert.Equal("Nora Named", read.Comments[1].Author.Name);
        var sent = JsonSerializer.Serialize(read, JsonSerializerOptions.Web);
        Assert.All(
            new[] { "Dorothea", "Quast", dorothea.Id.ToString(), named.Id.ToString() },
            told => Assert.DoesNotContain(told, sent, StringComparison.OrdinalIgnoreCase));
        var newest = Ok<DeviceSectionComments>(await mine.CommentsAsync(w, limit: 1));
        Assert.Equal(("three", 3), (Assert.Single(newest.Comments).Text, newest.Total));
    }

    [Fact]
    public async Task AHiddenGym_IsA404OnEveryRoute_ForEverybodyButItsPeople()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await GymKit.HideAsync(h, w.GymId);

        foreach (var who in new[] { await GymKit.AccountAsync(h, "climber"), await GymKit.AccountAsync(h, "root", appAdmin: true) })
        {
            await AllMissingAsync(new DeviceSectionBoulderKit(h, who), w);
        }

        Ok<DeviceSectionBoulderPage>(await new DeviceSectionBoulderKit(h, w.Moderator).GetAsync(w));
    }

    [Fact]
    public async Task ATakenDownBoulder_IsA404ForClimbers_AndReadByTheGymsPeople()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == w.BoulderId)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.TakenDown, BoulderTakeDown.ByGym));
        }

        await AllMissingAsync(new DeviceSectionBoulderKit(h, await GymKit.AccountAsync(h, "climber")), w);
        var read = Ok<DeviceSectionBoulderPage>(await new DeviceSectionBoulderKit(h, w.Owner).GetAsync(w));
        Assert.Equal((true, false), (read.IsTakenDown, read.MayTakePart));
    }

    [Fact]
    public async Task AnotherGymsAddress_AndAWallsBoulder_AreA404()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var onWall = await VisitFixture.SeedBoulderAsync(h, h.WallId);
        var w = await SectionKit.WorldAsync(h);
        var (otherGym, _) = await GymKit.GymAsync(h, "Another gym");
        await GymKit.PutWallIntoAsync(h, w.GymId);

        var owner = new DeviceSectionBoulderKit(h, w.Owner);

        Assert.Equal(404, Status(await owner.GetAsync(w, gymId: otherGym)));
        Assert.Equal(404, Status(await new DeviceSectionBoulderKit(h, h.Owner).GetAsync(w, boulderId: onWall)));
        Assert.Equal(404, Status(await owner.GetAsync(w, boulderId: Guid.NewGuid())));
    }

    [Fact]
    public async Task AClosedSection_IsReadByTheTeamAndAppAdmins_AndTakesNothing()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(s => s.Id == w.SectionId).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false));
        }

        var climber = new DeviceSectionBoulderKit(h, await GymKit.AccountAsync(h, "climber"));
        Assert.Equal(404, Status(await climber.GetAsync(w)));
        Assert.Equal(404, Status(await climber.CommentsAsync(w)));

        var root = await GymKit.AccountAsync(h, "root", appAdmin: true);
        Assert.Equal(403, Status(await new DeviceSectionBoulderKit(h, root).UploadAsync(w)));

        foreach (var who in new[] { w.Owner, w.Moderator, root })
        {
            var team = new DeviceSectionBoulderKit(h, who);
            var read = Ok<DeviceSectionBoulderPage>(await team.GetAsync(w));
            Assert.Equal((true, false), (read.IsSectionClosed, read.MayTakePart));
            Ok<DeviceSectionComments>(await team.CommentsAsync(w));
        }
    }

    private static async Task AllMissingAsync(DeviceSectionBoulderKit kit, SectionWorld w)
    {
        foreach (var (name, call) in kit.Routes(w))
        {
            // Taking one's own vote back always works, and says nothing of what is there.
            Assert.Equal((name, name == "take back" ? 200 : 404), (name, Status(await call())));
        }
    }
}
