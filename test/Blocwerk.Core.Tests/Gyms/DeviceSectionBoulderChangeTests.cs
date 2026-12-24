// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.DeviceWrites;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using static Blocwerk.Core.Tests.Gyms.DeviceSectionBoulderKit;
using static Blocwerk.Core.Tests.Gyms.DeviceSectionWriteKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Adding, changing, archiving and bringing back a section's boulder from the app.</summary>
public sealed class DeviceSectionBoulderChangeTests
{
    [Fact]
    public async Task AClimberWhoMayAdd_AddsAndChanges_ButNotTheGrade()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await ClimbersAddAsync(h, w);
        var climber = new DeviceSectionWriteKit(h, await GymKit.AccountAsync(h, "climber"));

        var added = Ok<DeviceSectionBoulder>(await climber.AddAsync(w));
        var changed = Ok<DeviceSectionBoulder>(
            await climber.Changes.Edit(w.GymId, added.Id, new DeviceSectionBoulderRequest(null, null, "blue", "Dach", null, "no arete")));

        Assert.Equal(("Dach", "6A", "blue", "no arete"), (changed.Name, changed.Grade, changed.HoldColor, changed.Rule));
        Refused(400, SectionBoulderService.GradeIsTheGymsMessage, await climber.Changes.Edit(w.GymId, added.Id, Sent("6B", "blue")));
        Refused(403, SectionBoulderService.NotAllowed, await climber.Changes.Edit(w.GymId, w.BoulderId, Sent(null)));
        Refused(403, SectionBoulderService.NotAllowed, await climber.Changes.BringBackAll(w.GymId, w.BoulderId));
    }

    [Fact]
    public async Task ABadBody_IsA400WithAMessage()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var team = new DeviceSectionWriteKit(h, w.Moderator);
        var later = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2);

        Refused(400, SectionBoulderService.ColorMessage, await team.AddAsync(w, Sent(color: "beige")));
        Refused(400, SectionBoulderService.ColorMessage, await team.AddAsync(w, Sent(color: null)));
        Refused(400, SectionBoulderService.GradeMessage, await team.AddAsync(w, Sent(grade: null)));
        Refused(400, SectionBoulderService.SetOnMessage, await team.AddAsync(w, Sent() with { SetOn = later }));
        Refused(400, SectionBoulderService.ColorMessage, await team.Adds.Add(w.GymId, w.SectionId, null));
        Refused(400, SectionBoulderService.ColorMessage, await team.Changes.Edit(w.GymId, w.BoulderId, null));
        Refused(400, ClientRequestIds.EmptyMessage, await team.AddAsync(w, Sent(key: Guid.Empty)));
    }

    [Fact]
    public async Task AnAddSentAgain_AnswersTheSameBoulder()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var team = new DeviceSectionWriteKit(h, w.Moderator);
        var request = Sent(key: Guid.NewGuid());

        var first = Ok<DeviceSectionBoulder>(await team.AddAsync(w, request));
        var again = Ok<DeviceSectionBoulder>(await team.AddAsync(w, request));

        Assert.Equal(first.Id, again.Id);
        Assert.Equal(2, Ok<DeviceSectionBoulders>(await team.Reads.Boulders(w.GymId, w.SectionId)).Boulders.Count);
        var other = (await team.Sections.AddAsync(w.GymId, "Slab")).Id;
        Refused(400, DeviceGymBoulderAddController.KeyTaken, await team.Adds.Add(w.GymId, other, request));
    }

    [Fact]
    public async Task ASendWhileTheFirstStillRuns_WaitsForItsBoulder()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var team = new DeviceSectionWriteKit(h, w.Moderator);
        var key = Guid.NewGuid();
        var receipts = new DeviceWriteReceiptService(h.DbContextFactory);
        await receipts.ClaimAsync(w.Moderator.Id, key, DeviceGymBoulderAddController.ReceiptKind, w.SectionId, default);

        var second = team.AddAsync(w, Sent(key: key));
        Assert.False(second.IsCompleted);
        await receipts.CompleteAsync(w.Moderator.Id, key, w.BoulderId, default);

        Assert.Equal(w.BoulderId, Ok<DeviceSectionBoulder>(await second).Id);
    }

    [Fact]
    public async Task AFailedAdd_LeavesItsKeyFree()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var team = new DeviceSectionWriteKit(h, w.Moderator);
        var key = Guid.NewGuid();

        Refused(400, SectionBoulderService.ColorMessage, await team.AddAsync(w, Sent(color: "beige", key: key)));

        Ok<DeviceSectionBoulder>(await team.AddAsync(w, Sent(key: key)));
    }

    [Fact]
    public async Task ArchiveAndBringBack_AndTheReadsSayWhatIsOffered()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await ClimbersAddAsync(h, w);
        var who = await GymKit.AccountAsync(h, "climber");
        var climber = new DeviceSectionWriteKit(h, who);
        var team = new DeviceSectionBoulderKit(h, w.Moderator);
        var moderator = new DeviceSectionWriteKit(h, w.Moderator);
        var before = Ok<DeviceSectionBoulderPage>(await new DeviceSectionBoulderKit(h, who).GetAsync(w));
        Assert.Equal((false, false, true, false, 0), (before.MayEdit, before.MayGrade, before.MayArchive, before.MayBringBack, before.GoneBySamePerson));

        Assert.IsType<NoContentResult>(await climber.Changes.Archive(w.GymId, w.BoulderId));

        var gone = Ok<DeviceSectionBoulderPage>(await team.GetAsync(w));
        Assert.Equal((true, true, true), (gone.IsArchived, gone.MayEdit, gone.MayGrade));
        Assert.Equal((false, true, 1), (gone.MayArchive, gone.MayBringBack, gone.GoneBySamePerson));
        Refused(403, SectionBoulderService.NotAllowed, await climber.Changes.BringBack(w.GymId, w.BoulderId));
        Assert.Equal(new SectionBringBack(1, 0), Ok<SectionBringBack>(await moderator.Changes.BringBackAll(w.GymId, w.BoulderId)));
        Assert.IsType<NoContentResult>(await moderator.Changes.Archive(w.GymId, w.BoulderId));
        Assert.IsType<NoContentResult>(await moderator.Changes.BringBack(w.GymId, w.BoulderId));
        Assert.False(Ok<DeviceSectionBoulderPage>(await team.GetAsync(w)).IsArchived);
    }

    [Fact]
    public async Task Similar_AnswersTheSameColourNearTheGrade_AndNothingForUnknownValues()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var team = new DeviceSectionWriteKit(h, w.Moderator);
        var red = Ok<DeviceSectionBoulder>(await team.AddAsync(w)).Id;
        async Task<IEnumerable<Guid>> SimilarAsync(string? grade, string? color) =>
            Ok<IEnumerable<DeviceSectionBoulder>>(await team.Reads.Similar(w.GymId, w.SectionId, grade, color)).Select(b => b.Id);

        Assert.Equal([red], await SimilarAsync("6A+", "red"));
        Assert.Empty(await SimilarAsync("6A", "beige"));
        Assert.Empty(await SimilarAsync("11", "red"));
        Assert.Empty(await SimilarAsync(null, null));
        Assert.Equal(404, Status(await team.Reads.Similar(Guid.NewGuid(), w.SectionId, "6A", "red")));
    }

    private static void Refused(int status, string message, IActionResult result) =>
        Assert.Equal((status, message), (Status(result), Assert.IsType<ApiErrorResponse>(((ObjectResult)result).Value).Message));
}
