// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.Gyms.DeviceSectionBoulderKit;
using static Blocwerk.Core.Tests.Gyms.DeviceSectionWriteKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Managing sections from the app, and who is refused on every write.</summary>
public sealed class DeviceSectionManageTests
{
    [Fact]
    public async Task TheGymsPeople_AddRenameCloseAndOpenASection()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var owner = new DeviceSectionWriteKit(h, w.Owner);

        var slab = Ok<DeviceSectionName>(await owner.Manage.Add(w.GymId, new DeviceSectionNameRequest("Slab"), owner.Gyms));
        Assert.IsType<NoContentResult>(await owner.Manage.Rename(w.GymId, slab.Id, new DeviceSectionNameRequest("Arch")));
        Assert.IsType<NoContentResult>(await owner.Manage.Close(w.GymId, slab.Id));

        Assert.Equal([new DeviceSectionName(slab.Id, "Arch")], await ClosedAsync(owner, w));
        var read = Ok<DeviceSectionBoulders>(await owner.Reads.Boulders(w.GymId, slab.Id));
        Assert.Equal((true, false, true), (read.IsClosed, read.MayAdd, read.MayManage));
        Refused(403, SectionBoulderService.NotAllowed, await owner.Adds.Add(w.GymId, slab.Id, Sent()));
        Assert.IsType<NoContentResult>(await owner.Manage.Open(w.GymId, slab.Id));
        Assert.Empty(await ClosedAsync(owner, w));
        Refused(400, GymSectionService.NameMessage, await owner.Manage.Rename(w.GymId, slab.Id, null));
        Refused(400, GymSectionService.SameNameMessage, await owner.Manage.Add(w.GymId, new DeviceSectionNameRequest("Cave"), owner.Gyms));
    }

    [Fact]
    public async Task AResetIsUndone_WithTheTimeTheReadAnswered()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var team = new DeviceSectionWriteKit(h, w.Moderator);

        var reset = Ok<object>(await team.Manage.Reset(w.GymId, w.SectionId));
        Assert.Equal("""{"archived":1}""", JsonSerializer.Serialize(reset, JsonSerializerOptions.Web));

        var read = Ok<DeviceSectionBoulders>(await team.Reads.Boulders(w.GymId, w.SectionId));
        var sent = JsonSerializer.Serialize(new { at = read.LastReset!.At }, JsonSerializerOptions.Web);
        var body = JsonSerializer.Deserialize<DeviceSectionUndoResetRequest>(sent, JsonSerializerOptions.Web)!;

        // The same moment as a phone in another time zone would write it.
        var elsewhere = new DeviceSectionUndoResetRequest(body.At!.Value.ToOffset(TimeSpan.FromHours(2)));

        Assert.Equal(new SectionBringBack(1, 0), Ok<SectionBringBack>(await team.Manage.UndoReset(w.GymId, w.SectionId, elsewhere)));
        Refused(400, SectionBoulderService.NoResetMessage, await team.Manage.UndoReset(w.GymId, w.SectionId, body));
        Refused(400, DeviceGymSectionWritesController.AtMessage, await team.Manage.UndoReset(w.GymId, w.SectionId, null));
    }

    [Fact]
    public async Task AClimber_ManagesNothing_AndReadsNoClosedSections()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = new DeviceSectionWriteKit(h, await GymKit.AccountAsync(h, "climber"));

        var read = Ok<DeviceSectionBoulders>(await climber.Reads.Boulders(w.GymId, w.SectionId));
        Assert.Equal((false, false, null), (read.MayAdd, read.MayManage, read.LastReset));
        Refused(403, SectionBoulderService.NotAllowed, await climber.AddAsync(w));
        Refused(403, SectionBoulderService.NotAllowed, await climber.Changes.Archive(w.GymId, w.BoulderId));
        Refused(403, SectionBoulderService.NotAllowed, await climber.Manage.Reset(w.GymId, w.SectionId));
        Refused(403, GymSectionService.NotAllowed, await climber.Manage.Close(w.GymId, w.SectionId));
        Refused(403, GymSectionService.NotAllowed, await climber.Manage.Add(w.GymId, new DeviceSectionNameRequest("Slab"), climber.Gyms));
        Refused(403, GymSectionService.NotAllowed, await climber.Reads.Closed(w.GymId, climber.Sections));
    }

    [Fact]
    public async Task ABarredClimber_WritesNothing()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await ClimbersAddAsync(h, w);
        var barred = await GymKit.AccountAsync(h, "barred");
        await using (var db = h.CreateContext())
        {
            db.GymBars.Add(new GymBar { GymId = w.GymId, UserId = barred.Id, BarredById = w.Owner.Id });
            await db.SaveChangesAsync();
        }

        await AllAnswerAsync(new DeviceSectionWriteKit(h, barred), w, w.GymId, 403);
    }

    [Fact]
    public async Task AnotherGyms_AndAHiddenGyms_AreA404OnEveryWrite()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (otherGym, otherOwner) = await GymKit.GymAsync(h, "Another gym");

        await AllAnswerAsync(new DeviceSectionWriteKit(h, otherOwner), w, otherGym, 404);
        await AllAnswerAsync(new DeviceSectionWriteKit(h, w.Owner), w, otherGym, 404);
        await GymKit.HideAsync(h, w.GymId);
        var stranger = new DeviceSectionWriteKit(h, await GymKit.AccountAsync(h, "climber"));
        await AllAnswerAsync(stranger, w, w.GymId, 404);
        Refused(404, GymService.NotFoundMessage, await stranger.Reads.Closed(w.GymId, stranger.Sections));
        Refused(404, GymService.NotFoundMessage, await stranger.Manage.Add(w.GymId, new DeviceSectionNameRequest("Slab"), stranger.Gyms));
        Refused(404, GymService.NotFoundMessage, await stranger.Reads.Closed(Guid.NewGuid(), stranger.Sections));
    }

    [Fact]
    public async Task BeforeTheCommunityRules_EveryWriteSaysSo()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == w.Moderator.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.TermsAcceptedAt, (DateTimeOffset?)null));
        }

        w.Moderator.TermsAcceptedAt = null;

        foreach (var (name, call) in new DeviceSectionWriteKit(h, w.Moderator).Writes(w, w.GymId))
        {
            var refused = Assert.IsType<ObjectResult>(await call());
            Assert.Equal((name, 403, TermsNotAcceptedException.Code), (name, refused.StatusCode, Assert.IsType<ApiErrorResponse>(refused.Value).Code));
        }
    }

    private static async Task<List<DeviceSectionName>> ClosedAsync(DeviceSectionWriteKit kit, SectionWorld w) =>
        Ok<IEnumerable<DeviceSectionName>>(await kit.Reads.Closed(w.GymId, kit.Sections)).ToList();

    private static async Task AllAnswerAsync(DeviceSectionWriteKit kit, SectionWorld w, Guid gymId, int status)
    {
        foreach (var (name, call) in kit.Writes(w, gymId))
        {
            Assert.Equal((name, status), (name, Status(await call())));
        }
    }

    private static void Refused(int status, string message, IActionResult result) =>
        Assert.Equal((status, message), (Status(result), Assert.IsType<ApiErrorResponse>(((ObjectResult)result).Value).Message));
}
