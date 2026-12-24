// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Moderation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Reports from a gym's sections: what can be reported, who is told, and that the gym reads neither reporter nor author.</summary>
public sealed class GymSectionReportTests
{
    [Fact]
    public async Task TheGymReadsAReport_WithoutTheReporterOrTheAuthor_AndTheAppAdminsReadBoth()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (anna, reporter) = (await GymSectionNamesTests.PersonAsync(h, "Anna Berg"), await GymSectionNamesTests.PersonAsync(h, "Rita Reporter"));
        var appAdmin = await GymKit.AccountAsync(h, "app-admin", appAdmin: true);
        var comment = await new ClimberKit(h, anna).Comments.AddCommentAsync(w.BoulderId, "Anna says it stinks here");
        var push = Substitute.For<IPushNotificationService>();

        var report = await FileAsync(h, reporter, ReportTargetKind.Comment, comment.Id, push);

        Assert.Equal((w.SectionId, anna.Id, false), (report.WallId, report.TargetUserId, report.AppAdminsOnly));
        await push.Received(1).NotifyContentReportedAsync(
            w.SectionId,
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.ToHashSet().SetEquals(new[] { w.Owner.Id, w.Moderator.Id })),
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { appAdmin.Id })));
        foreach (var who in new[] { w.Owner, w.Moderator })
        {
            var view = Assert.Single(await ReportsAs(h, who).ListAsync(w.GymId, openOnly: true));
            Assert.Equal(("Cave", ReportTargetKind.Comment, comment.Id), (view.SectionName, view.TargetKind, view.TargetId));
            Assert.Contains("stinks here", view.Text, StringComparison.Ordinal);
            var sent = JsonSerializer.Serialize(view);
            Assert.All(new[] { "Anna", "Rita", anna.Id.ToString(), reporter.Id.ToString() }, told => Assert.DoesNotContain(told, sent, StringComparison.OrdinalIgnoreCase));
        }

        h.ActingUser = appAdmin;
        var full = Assert.Single(await ModerationScenario.Reports(h).ListAsync(null, openOnly: true));
        Assert.Equal((anna.Id, reporter.Id), (full.TargetUserId, full.ReporterId));
    }

    [Fact]
    public async Task TheWallsQueue_WhichNamesTheAuthor_RefusesASection()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (author, reporter) = (await GymKit.AccountAsync(h, "author"), await GymKit.AccountAsync(h, "reporter"));
        var report = await FileAsync(h, reporter, ReportTargetKind.Comment, await LeaveAsync(h, w, author, ReportTargetKind.Comment));

        foreach (var who in new[] { w.Owner, w.Moderator })
        {
            h.ActingUser = who;
            var queue = ModerationScenario.Reports(h);
            await RefusedAsWallAsync(() => queue.ListAsync(w.SectionId, openOnly: false));
            await RefusedAsWallAsync(() => queue.CountOpenAsync(w.SectionId));
            await RefusedAsWallAsync(() => queue.DismissAsync(w.SectionId, report.Id));
            await RefusedAsWallAsync(() => queue.RemoveAsync(w.SectionId, report.Id));
        }

        // Refused, and nothing happened: the gym's own queue still has it open.
        Assert.Equal(ReportStatus.Open, Assert.Single(await ReportsAs(h, w.Owner).ListAsync(w.GymId, openOnly: false)).Status);
        Assert.Equal(1, (await ClimberKit.CountAsync(h, w.BoulderId)).Comments);
    }

    [Fact]
    public async Task ABoulderByWhoRunsTheGym_IsArchivedByAnAppAdmin_AndOneOnAWallStays()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var w = await SectionKit.WorldAsync(h);
        var (reporter, appAdmin) = (await GymKit.AccountAsync(h, "reporter"), await GymKit.AccountAsync(h, "app-admin", appAdmin: true));
        Guid onWall;
        await using (var db = h.CreateContext())
        {
            var boulder = new Boulder { WallId = h.WallId, Name = "On the wall", CreatedByUserId = reporter.Id };
            db.Boulders.Add(boulder);
            await db.SaveChangesAsync();
            onWall = boulder.Id;
        }

        // The moderator added the section's boulder, so only the app admins are told of it.
        var inSection = await FileAsync(h, reporter, ReportTargetKind.Boulder, w.BoulderId);
        var ofWall = await FileAsync(h, h.Owner, ReportTargetKind.Boulder, onWall);
        h.ActingUser = appAdmin;
        var queue = ModerationScenario.Reports(h);

        Assert.True((await queue.RemoveAsync(null, inSection.Id)).InSection);
        Assert.False((await queue.RemoveAsync(null, ofWall.Id)).InSection);

        await using var read = h.CreateContext();
        Assert.Equal([w.BoulderId], await read.Boulders.IgnoreQueryFilters().Where(b => b.IsArchived).Select(b => b.Id).ToListAsync());
    }

    [Fact]
    public async Task ABouldersName_IsReadWithoutNames()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (anna, reporter) = (await GymSectionNamesTests.PersonAsync(h, "Annabel"), await GymKit.AccountAsync(h, "reporter"));
        await new ClimberKit(h, anna).Comments.AddCommentAsync(w.BoulderId, "Nice");
        await FileAsync(h, reporter, ReportTargetKind.Boulder, await AddBoulderAsync(h, w, anna, "Annabel is slow"));

        var text = Assert.Single(await ReportsAs(h, w.Owner).ListAsync(w.GymId, openOnly: true)).Text;

        Assert.Contains("is slow", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Annabel", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AnUnconvertedClip_AndSomebodyElsesDraft_CannotBeReported()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (author, reporter) = (await GymSectionNamesTests.PersonAsync(h, "Clara Stein", shares: true), await GymKit.AccountAsync(h, "reporter"));
        var clip = await new ClimberKit(h, author).AddVideoAsync(w.BoulderId);
        var draft = await AddBoulderAsync(h, w, author, "Nearly done", draft: true);

        await RefusedAsync(h, reporter, ReportTargetKind.BetaVideo, clip.Id);
        await RefusedAsync(h, reporter, ReportTargetKind.Boulder, draft);

        // The same clip once it is converted: the refusal above was about that alone.
        await ClimberKit.ConvertedAsync(h);
        await FileAsync(h, reporter, ReportTargetKind.BetaVideo, clip.Id);
    }

    [Theory]
    [InlineData(ClipStates.FailedButClean)]
    [InlineData(ClipStates.OldReady)]
    [InlineData(ClipStates.RefusedReady)]
    [InlineData(ClipStates.RefusedFailed)]
    public async Task AClipItsUploaderHasAlone_CannotBeReported(string state)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var author = await GymSectionNamesTests.PersonAsync(h, "Clara Stein", shares: true);
        var clip = await new ClimberKit(h, author).AddVideoAsync(w.BoulderId);
        await ClipStates.PutAsync(h, clip.Id, state);

        await RefusedAsync(h, await GymKit.AccountAsync(h, "reporter"), ReportTargetKind.BetaVideo, clip.Id);
        await RefusedAsync(h, w.Moderator, ReportTargetKind.BetaVideo, clip.Id);
    }

    [Theory]
    [InlineData(ReportTargetKind.Comment)]
    [InlineData(ReportTargetKind.BetaVideo)]
    [InlineData(ReportTargetKind.Boulder)]
    public async Task RemovingIt_TakesTheContentAway_AndClosesEveryReportOnIt(ReportTargetKind kind)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (author, first, second) = (await GymSectionNamesTests.PersonAsync(h, "Clara Stein", shares: true), await GymKit.AccountAsync(h, "first"), await GymKit.AccountAsync(h, "second"));
        var target = await LeaveAsync(h, w, author, kind);
        await FileAsync(h, first, kind, target);
        await FileAsync(h, second, kind, target);
        var service = ReportsAs(h, w.Moderator);

        await service.RemoveAsync(w.GymId, (await service.ListAsync(w.GymId, openOnly: true))[0].Id);

        Assert.Empty(await service.ListAsync(w.GymId, openOnly: true));
        Assert.All(await service.ListAsync(w.GymId, openOnly: false), r => Assert.Equal((ReportStatus.Removed, null), (r.Status, r.Text)));
        await using var db = h.CreateContext();
        Assert.False(await db.BoulderComments.IgnoreQueryFilters().AnyAsync(c => c.Id == target));
        Assert.False(await db.BetaVideos.IgnoreQueryFilters().AnyAsync(v => v.Id == target));
        Assert.Equal(kind == ReportTargetKind.Boulder, await db.Boulders.IgnoreQueryFilters().AnyAsync(b => b.Id == target && b.IsArchived));
    }

    [Fact]
    public async Task OnlyWhatTheReporterIsShown_CanBeReported()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (anna, reporter) = (await GymSectionNamesTests.PersonAsync(h, "Anna Berg"), await GymKit.AccountAsync(h, "reporter"));
        var kit = new ClimberKit(h, anna);
        var (comment, clip) = (await kit.Comments.AddCommentAsync(w.BoulderId, "Nice"), await kit.AddVideoAsync(w.BoulderId));
        await ClimberKit.ConvertedAsync(h);

        // A clip of who does not share, and a person: neither is shown.
        await RefusedAsync(h, reporter, ReportTargetKind.BetaVideo, clip.Id);
        await RefusedAsync(h, reporter, ReportTargetKind.Person, anna.Id, w.SectionId);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == anna.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SharedInfoInGymsBefore, true));
        }

        await RefusedAsync(h, reporter, ReportTargetKind.Comment, comment.Id);
        await FileAsync(h, reporter, ReportTargetKind.Boulder, w.BoulderId);
        await GymKit.HideAsync(h, w.GymId);
        await RefusedAsync(h, await GymKit.AccountAsync(h, "another"), ReportTargetKind.Boulder, w.BoulderId);
    }

    [Fact]
    public async Task AReportAboutWhoRunsTheGym_GoesToTheAppAdminsAlone_AndSomebodyBarredCanStillReport()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var barred = await GymKit.AccountAsync(h, "barred");
        await using (var db = h.CreateContext())
        {
            db.GymBars.Add(new GymBar { GymId = w.GymId, UserId = barred.Id, BarredById = w.Owner.Id });
            await db.SaveChangesAsync();
        }

        // The moderator added the boulder.
        var report = await FileAsync(h, barred, ReportTargetKind.Boulder, w.BoulderId);

        Assert.True(report.AppAdminsOnly);
        Assert.Empty(await ReportsAs(h, w.Owner).ListAsync(w.GymId, openOnly: false));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ReportsAs(h, w.Owner).DismissAsync(w.GymId, report.Id));
    }

    [Fact]
    public async Task OnlyWhoRunsThisGym_ReadsOrClosesItsReports()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (author, reporter) = (await GymKit.AccountAsync(h, "author"), await GymKit.AccountAsync(h, "reporter"));
        var report = await FileAsync(h, reporter, ReportTargetKind.Comment, await LeaveAsync(h, w, author, ReportTargetKind.Comment));
        var (otherId, otherOwner) = await GymKit.GymAsync(h, "Another gym");
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ReportsAs(h, reporter).ListAsync(w.GymId, openOnly: true));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ReportsAs(h, otherOwner).DismissAsync(w.GymId, report.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ReportsAs(h, otherOwner).RemoveAsync(otherId, report.Id));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => ReportsAs(h, w.Owner, kiosk).ListAsync(w.GymId, openOnly: true));
        Assert.Equal(1, (await ClimberKit.CountAsync(h, w.BoulderId)).Comments);

        await ReportsAs(h, w.Owner).DismissAsync(w.GymId, report.Id);
        Assert.Equal(ReportStatus.Dismissed, Assert.Single(await ReportsAs(h, w.Owner).ListAsync(w.GymId, openOnly: false)).Status);
        Assert.Equal(1, (await ClimberKit.CountAsync(h, w.BoulderId)).Comments);
    }

    internal static GymReportService ReportsAs(WallTestHarness h, User who, IKioskContext? kiosk = null)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        var kit = new ClimberKit(h, who);
        return new GymReportService(h.DbContextFactory, current, kit.Comments, kit.Videos, NullLogger<GymReportService>.Instance, kiosk);
    }

    internal static Task<ContentReport> FileAsync(
        WallTestHarness h, User who, ReportTargetKind kind, Guid target, IPushNotificationService? push = null, Guid? wallId = null)
    {
        h.ActingUser = who;
        return ModerationScenario.Reports(h, push).FileAsync(new ContentReportRequest(kind, target, wallId, ReportReason.Offensive, null));
    }

    private static async Task RefusedAsWallAsync(Func<Task> ask) =>
        Assert.Equal(SectionGuard.Refusal, (await Assert.ThrowsAsync<UnauthorizedAccessException>(ask)).Message);

    private static async Task RefusedAsync(WallTestHarness h, User who, ReportTargetKind kind, Guid target, Guid? wallId = null) =>
        Assert.Equal("Content not found", (await Assert.ThrowsAsync<InvalidOperationException>(() => FileAsync(h, who, kind, target, wallId: wallId))).Message);

    private static async Task<Guid> LeaveAsync(WallTestHarness h, SectionWorld w, User who, ReportTargetKind kind)
    {
        var kit = new ClimberKit(h, who);
        switch (kind)
        {
            case ReportTargetKind.Comment:
                return (await kit.Comments.AddCommentAsync(w.BoulderId, "Rude words")).Id;
            case ReportTargetKind.BetaVideo:
                var clip = await kit.AddVideoAsync(w.BoulderId);
                await ClimberKit.ConvertedAsync(h);
                return clip.Id;
            default:
                return await AddBoulderAsync(h, w, who, "Rude name");
        }
    }

    private static async Task<Guid> AddBoulderAsync(WallTestHarness h, SectionWorld w, User who, string name, bool draft = false)
    {
        await using var db = h.CreateContext();
        var boulder = new Boulder { WallId = w.SectionId, Name = name, CreatedByUserId = who.Id, IsDraft = draft };
        db.Boulders.Add(boulder);
        await db.SaveChangesAsync();
        return boulder.Id;
    }
}
