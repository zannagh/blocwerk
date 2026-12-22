// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Abstractions;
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

    private static GymReportService ReportsAs(WallTestHarness h, User who, IKioskContext? kiosk = null)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        var kit = new ClimberKit(h, who);
        return new GymReportService(h.DbContextFactory, current, kit.Comments, kit.Videos, NullLogger<GymReportService>.Instance, kiosk);
    }

    private static Task<ContentReport> FileAsync(
        WallTestHarness h, User who, ReportTargetKind kind, Guid target, IPushNotificationService? push = null, Guid? wallId = null)
    {
        h.ActingUser = who;
        return ModerationScenario.Reports(h, push).FileAsync(new ContentReportRequest(kind, target, wallId, ReportReason.Offensive, null));
    }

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
                await using (var db = h.CreateContext())
                {
                    var boulder = new Boulder { WallId = w.SectionId, Name = "Rude name", CreatedByUserId = who.Id };
                    db.Boulders.Add(boulder);
                    await db.SaveChangesAsync();
                    return boulder.Id;
                }
        }
    }
}
