// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Tests.Moderation;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A section's boulder that was taken down: who still reads it, who changes it and who brings it back.</summary>
public sealed class SectionBoulderTakeDownTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task AfterAReport_OnlyTheGymsPeopleAndWhoAddedItReadIt(bool byAppAdmin, bool archivedBefore)
    {
        using var h = new WallTestHarness();
        var (w, author, boulder) = await WorldAsync(h);
        var reader = await GymKit.AccountAsync(h, "reader");
        await new ClimberKit(h, reader).Comments.AddCommentAsync(boulder, "Rude indeed");
        if (archivedBefore)
        {
            await As(h, w.Moderator).ArchiveAsync(boulder);
        }

        await RemoveAsync(h, w, boulder, byAppAdmin);

        Assert.Empty((await As(h, reader).ListAsync(w.SectionId, archived: true))!.Boulders);
        Assert.Null(await As(h, reader).GetAsync(boulder));
        Assert.Empty((await new ClimberKit(h, reader).Comments.GetCommentsAsync(boulder)).Items);
        foreach (var (name, write) in new ClimberKit(h, reader).Writes(boulder).Concat(new ClimberKit(h, author).Writes(boulder)))
        {
            Assert.True(await Record.ExceptionAsync(write) is not null, $"{name} went through");
        }

        foreach (var who in new[] { author, w.Moderator, w.Owner })
        {
            Assert.True(Assert.Single((await As(h, who).ListAsync(w.SectionId, archived: true))!.Boulders).IsTakenDown);
            Assert.Equal("Rude name", (await As(h, who).GetAsync(boulder))!.Boulder.Name);
        }

        // The gym's people change it or bring it back; they add nothing to it either.
        var stored = await ClimberKit.CountAsync(h, boulder);
        foreach (var (name, write) in new ClimberKit(h, w.Moderator).Writes(boulder))
        {
            Assert.True(await Record.ExceptionAsync(write) is InvalidOperationException, $"{name} by the team");
        }

        Assert.Equal(stored, await ClimberKit.CountAsync(h, boulder));

        var team = (await As(h, w.Moderator).GetAsync(boulder))!;
        Assert.Equal((true, !byAppAdmin, false), (team.MayEdit, team.MayBringBack, team.MayTakePart));
        await As(h, w.Moderator).EditAsync(boulder, new SectionBoulderInput(null, "blue", "Renamed"));
        await As(h, w.Moderator).EditAsync(boulder, new SectionBoulderInput(null, "blue", "Rude name"));

        var own = (await As(h, author).GetAsync(boulder))!;
        Assert.Equal((false, false, false), (own.MayEdit, own.MayBringBack, own.MayTakePart));
        await RefusedAsync(() => As(h, author).EditAsync(boulder, new SectionBoulderInput(null, "blue")));
        await RefusedAsync(() => As(h, author).BringBackAsync(boulder));
    }

    [Fact]
    public async Task WhatTheGymTookDown_TheGymBringsBack_AndEverybodyReadsItAgain()
    {
        using var h = new WallTestHarness();
        var (w, _, boulder) = await WorldAsync(h);
        var reader = await GymKit.AccountAsync(h, "reader");
        await RemoveAsync(h, w, boulder, byAppAdmin: false);
        await RefusedAsync(() => As(h, reader).BringBackAsync(boulder));
        Assert.True((await As(h, w.Moderator).GetAsync(boulder))!.MayBringBack);

        await As(h, w.Moderator).BringBackAsync(boulder);

        Assert.Null(await MarkAsync(h, boulder));
        Assert.Contains((await As(h, reader).ListAsync(w.SectionId))!.Boulders, b => b.Id == boulder);
        await As(h, w.Moderator).ArchiveAsync(boulder);
        Assert.False((await As(h, reader).GetAsync(boulder))!.Boulder.IsTakenDown);
    }

    [Fact]
    public async Task WhatAnAppAdminTookDown_OnlyAnAppAdminBringsBack_AlsoAfterTheGymRemovedItToo()
    {
        using var h = new WallTestHarness();
        var (w, _, boulder) = await WorldAsync(h);
        await RemoveAsync(h, w, boulder, byAppAdmin: true);
        await GymSectionReportTests.FileAsync(h, w.Owner, ReportTargetKind.Boulder, boulder);
        var gym = GymSectionReportTests.ReportsAs(h, w.Moderator);
        await gym.RemoveAsync(w.GymId, Assert.Single(await gym.ListAsync(w.GymId, openOnly: true)).Id);

        Assert.Equal(BoulderTakeDown.ByAppAdmin, await MarkAsync(h, boulder));
        foreach (var who in new[] { w.Moderator, w.Owner })
        {
            Assert.False((await As(h, who).GetAsync(boulder))!.MayBringBack);
            await RefusedAsync(() => As(h, who).BringBackAsync(boulder));
        }

        await As(h, await GymKit.AccountAsync(h, "second-admin", appAdmin: true)).BringBackAsync(boulder);
        Assert.Null(await MarkAsync(h, boulder));
        Assert.Contains((await As(h, w.Owner).ListAsync(w.SectionId))!.Boulders, b => b.Id == boulder);
    }

    [Theory]
    [InlineData(BoulderTakeDown.ByGym)]
    [InlineData(BoulderTakeDown.ByAppAdmin)]
    public async Task NobodyChangesOrBringsBackTheirOwn(BoulderTakeDown by)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == w.Moderator.Id && by == BoulderTakeDown.ByAppAdmin).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, IdentityRole.Admin));
            await SectionBoulders.TakeDownAsync(db, w.BoulderId, by, default);
        }

        // The moderator added it, and is an app admin in the second case.
        var own = (await As(h, w.Moderator).GetAsync(w.BoulderId))!;
        Assert.Equal((false, false), (own.MayEdit, own.MayBringBack));
        await RefusedAsync(() => As(h, w.Moderator).BringBackAsync(w.BoulderId));
        await RefusedAsync(() => As(h, w.Moderator).EditAsync(w.BoulderId, new SectionBoulderInput("6A", "blue")));

        var other = by == BoulderTakeDown.ByGym ? w.Owner : await GymKit.AccountAsync(h, "app-admin", appAdmin: true);
        await As(h, other).BringBackAsync(w.BoulderId);
        Assert.Null(await MarkAsync(h, w.BoulderId));
    }

    [Fact]
    public async Task AnAppAdminWithoutARole_BringsBackNothingElse()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await As(h, w.Moderator).ArchiveAsync(w.BoulderId);

        var appAdmin = await GymKit.AccountAsync(h, "app-admin", appAdmin: true);
        await RefusedAsync(() => As(h, appAdmin).BringBackAsync(w.BoulderId));
    }

    [Fact]
    public async Task AResetAndAnOrdinaryArchive_StayReadableForEverybody()
    {
        using var h = new WallTestHarness();
        var (w, _, boulder) = await WorldAsync(h);
        await As(h, w.Moderator).ArchiveAsync(boulder);
        await As(h, w.Moderator).ResetAsync(w.SectionId);

        var reader = As(h, await GymKit.AccountAsync(h, "reader"));
        var archive = (await reader.ListAsync(w.SectionId, archived: true))!.Boulders;
        Assert.Equal(new[] { boulder, w.BoulderId }.Order(), archive.Select(b => b.Id).Order());
        Assert.DoesNotContain(archive, b => b.IsTakenDown);
        Assert.NotNull(await reader.GetAsync(boulder));
    }

    [Fact]
    public async Task WhatSomebodyBarredAdded_IsTakenDown_AlsoWhatWasArchivedBefore()
    {
        using var h = new WallTestHarness();
        var (w, author, boulder) = await WorldAsync(h);
        var second = (await As(h, author).AddAsync(w.SectionId, new SectionBoulderInput("6A", "red"))).Id;
        await As(h, w.Moderator).ArchiveAsync(second);
        var bars = GymBarTests.BarsAs(h, w.Owner);
        await bars.BarAsync(w.GymId, ReportTargetKind.Boulder, boulder);

        Assert.Equal(2, await bars.TakeDownAsync(w.GymId, Assert.Single(await bars.ListAsync(w.GymId)).Id));

        Assert.Equal(BoulderTakeDown.ByGym, await MarkAsync(h, boulder));
        Assert.Equal(BoulderTakeDown.ByGym, await MarkAsync(h, second));
        Assert.Empty((await As(h, await GymKit.AccountAsync(h, "reader")).ListAsync(w.SectionId, archived: true))!.Boulders);
    }

    [Fact]
    public async Task WhoRunsTheGymNoMore_ChangesNothingTheyAdded()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.GymMembers.IgnoreQueryFilters().Where(m => m.UserId == w.Moderator.Id).ExecuteDeleteAsync();
        }

        var service = As(h, w.Moderator);
        Assert.False((await service.GetAsync(w.BoulderId))!.MayEdit);
        await RefusedAsync(() => service.EditAsync(w.BoulderId, new SectionBoulderInput(null, "blue")));
        await RefusedAsync(() => service.ArchiveAsync(w.BoulderId));
    }

    private static SectionBoulderService As(WallTestHarness h, User who) => SectionBoulderServiceTests.BouldersAs(h, who);

    // A gym that lets climbers add boulders, and one that a climber added.
    private static async Task<(SectionWorld World, User Author, Guid BoulderId)> WorldAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Gyms.Where(g => g.Id == w.GymId).ExecuteUpdateAsync(s => s.SetProperty(g => g.ClimbersAddBoulders, true));
        }

        var author = await GymKit.AccountAsync(h, "author");
        return (w, author, (await As(h, author).AddAsync(w.SectionId, new SectionBoulderInput("6A", "red", "Rude name"))).Id);
    }

    // Reported by a climber, and removed in the app admins' queue or in the gym's.
    private static async Task RemoveAsync(WallTestHarness h, SectionWorld w, Guid boulderId, bool byAppAdmin)
    {
        var report = await GymSectionReportTests.FileAsync(h, await GymKit.AccountAsync(h, "reporter"), ReportTargetKind.Boulder, boulderId);
        if (byAppAdmin)
        {
            h.ActingUser = await GymKit.AccountAsync(h, "app-admin", appAdmin: true);
            await ModerationScenario.Reports(h).RemoveAsync(null, report.Id);
            return;
        }

        await GymSectionReportTests.ReportsAs(h, w.Moderator).RemoveAsync(w.GymId, report.Id);
    }

    private static async Task<BoulderTakeDown?> MarkAsync(WallTestHarness h, Guid boulderId)
    {
        await using var db = h.CreateContext();
        return await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == boulderId).Select(b => b.TakenDown).SingleAsync();
    }

    private static Task RefusedAsync(Func<Task> act) => Assert.ThrowsAsync<UnauthorizedAccessException>(act);
}
