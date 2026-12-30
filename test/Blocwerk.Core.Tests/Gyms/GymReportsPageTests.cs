// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Gyms;
using Blocwerk.Web.Components.Shared;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The pages where a gym's team handles reports and its admins bar people, and what each of them is offered.</summary>
public sealed class GymReportsPageTests
{
    private const string Bar = "Bar from this gym";

    [Fact]
    public async Task TheTeam_ReadsAReport_WithoutWhoReportedOrWroteIt_AndOnlyAnAdminBars()
    {
        using var h = new WallTestHarness();
        var (w, author, _) = await ReportedAsync(h);

        foreach (var (who, admin) in new[] { (w.Owner, true), (w.Moderator, false) })
        {
            var kit = await ReportsAsync(h, who, w);

            Assert.Contains("stinks here", kit.Html, StringComparison.Ordinal);
            Assert.Contains("Cave", kit.Html, StringComparison.Ordinal);
            Assert.Contains("Keep it", kit.Html, StringComparison.Ordinal);
            Assert.Contains("Delete comment", kit.Html, StringComparison.Ordinal);
            Assert.Equal(admin, kit.Html.Contains(Bar, StringComparison.Ordinal));
            var held = kit.Html + kit.State();
            Assert.All(new[] { "Anna", "Rita", author.Id.ToString() }, told => Assert.DoesNotContain(told, held, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public async Task WhoHasNoRole_ReadsAMissingGym()
    {
        using var h = new WallTestHarness();
        var (w, author, _) = await ReportedAsync(h);

        var html = (await ReportsAsync(h, author, w)).Html;

        Assert.Contains("Gym not found.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Blockhaus", html, StringComparison.Ordinal);
        Assert.DoesNotContain("stinks", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AReport_IsClosed_AndTheCommentGoesOrStays(bool remove)
    {
        using var h = new WallTestHarness();
        var (w, _, comment) = await ReportedAsync(h);

        await ReportsAsync(h, w.Moderator, w, async page =>
        {
            var report = Assert.Single(page.Shown);
            await (remove ? page.RemoveAsync(report) : page.DismissAsync(report));
            Assert.Null(page.Error);
            Assert.Empty(page.Shown);
            await page.ShowAsync(false);
            Assert.Equal(remove ? ReportStatus.Removed : ReportStatus.Dismissed, Assert.Single(page.Shown).Status);
        });

        await using var db = h.CreateContext();
        Assert.Equal(!remove, await db.BoulderComments.IgnoreQueryFilters().AnyAsync(c => c.Id == comment));
    }

    [Fact]
    public async Task AReportSomebodyElseHandled_IsSaidSo_AndLeavesTheList()
    {
        using var h = new WallTestHarness();
        var (w, _, _) = await ReportedAsync(h);

        await ReportsAsync(h, w.Moderator, w, async page =>
        {
            var report = Assert.Single(page.Shown);
            await GymSectionReportTests.ReportsAs(h, w.Owner).RemoveAsync(w.GymId, report.Id);
            await page.DismissAsync(report);
            Assert.Empty(page.Shown);
        });
    }

    [Fact]
    public async Task AnAdmin_BarsByAComment_AndTheSettingsListThem_WithoutTheNameOfWhoDoesNotShare()
    {
        using var h = new WallTestHarness();
        var (w, author, comment) = await ReportedAsync(h);
        var dialog = new Dictionary<string, object?> { ["GymId"] = w.GymId, ["Kind"] = ReportTargetKind.Comment, ["TargetId"] = comment };

        await GymPageKit.RenderAsync<GymBarDialog>(h, w.Owner, "gyms", dialog, whileOpen: async kit =>
        {
            await kit.The<GymBarDialog>().BarAsync();
            Assert.True(kit.The<GymBarDialog>().Done, kit.The<GymBarDialog>().Error);
        });

        await using (var db = h.CreateContext())
        {
            Assert.Equal(author.Id, (await db.GymBars.IgnoreQueryFilters().SingleAsync()).UserId);
            Assert.True(await db.BoulderComments.IgnoreQueryFilters().AnyAsync(c => c.Id == comment));
        }

        var admins = await SettingsAsync(h, w.Owner, w);
        Assert.Contains("Barred from this gym", admins.Html, StringComparison.Ordinal);
        Assert.Contains("Somebody who doesn", admins.Html, StringComparison.Ordinal);
        Assert.Contains("for a comment", admins.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Anna", admins.Html + admins.State(), StringComparison.Ordinal);
        Assert.DoesNotContain("Barred from this gym", (await SettingsAsync(h, w.Moderator, w)).Html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ReportStatus.Open)]
    [InlineData(ReportStatus.Removed)]
    public async Task ByItsReport_SomebodyIsBarred_AlsoOnceTheCommentIsDeleted(ReportStatus status)
    {
        using var h = new WallTestHarness();
        var (w, author, comment) = await ReportedAsync(h);
        await ReportsAsync(h, w.Owner, w, async page =>
        {
            var report = Assert.Single(page.Shown);
            if (status == ReportStatus.Removed)
            {
                await page.RemoveAsync(report);
            }

            var bars = GymBarTests.BarsAs(h, w.Owner);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymBarTests.BarsAs(h, w.Moderator).BarByReportAsync(w.GymId, report.Id));
            await Assert.ThrowsAsync<UserFacingException>(() => bars.BarByReportAsync(w.GymId, Guid.NewGuid()));
            await bars.BarByReportAsync(w.GymId, report.Id);
            await bars.BarByReportAsync(w.GymId, report.Id);
        });

        await using var db = h.CreateContext();
        var bar = await db.GymBars.IgnoreQueryFilters().SingleAsync();
        Assert.Equal((author.Id, ReportTargetKind.Comment), (bar.UserId, bar.FromKind));
        Assert.Equal(status == ReportStatus.Open, await db.BoulderComments.IgnoreQueryFilters().AnyAsync(c => c.Id == comment));
    }

    [Fact]
    public async Task AReportOfAnotherGym_BarsNobody()
    {
        using var h = new WallTestHarness();
        var (w, _, _) = await ReportedAsync(h);
        var (other, owner) = await GymKit.GymAsync(h, "Elsewhere");
        var report = Assert.Single(await GymSectionReportTests.ReportsAs(h, w.Owner).ListAsync(w.GymId, openOnly: true));

        await Assert.ThrowsAsync<UserFacingException>(() => GymBarTests.BarsAs(h, owner).BarByReportAsync(other, report.Id));

        await using var db = h.CreateContext();
        Assert.False(await db.GymBars.IgnoreQueryFilters().AnyAsync());
    }

    [Fact]
    public async Task WhoHelpsRunTheGym_IsNotBarred_AndTheDialogSaysSo()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var parameters = new Dictionary<string, object?> { ["GymId"] = w.GymId, ["Kind"] = ReportTargetKind.Boulder, ["TargetId"] = w.BoulderId };

        await GymPageKit.RenderAsync<GymBarDialog>(h, w.Owner, "gyms", parameters, whileOpen: async kit =>
        {
            await kit.The<GymBarDialog>().BarAsync();
            Assert.False(kit.The<GymBarDialog>().Done);
            Assert.Contains(GymBarService.NotPossibleMessage, kit.The<GymBarDialog>().Error, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task TheSettings_TakeDownWhatSomebodyAdded_AndLiftTheBar()
    {
        using var h = new WallTestHarness();
        var (w, author, comment) = await ReportedAsync(h);
        await GymBarTests.BarsAs(h, w.Owner).BarAsync(w.GymId, ReportTargetKind.Comment, comment);

        await SettingsAsync(h, w.Owner, w, async list =>
        {
            await list.TakeDownAsync(Assert.Single(list.Shown));
            Assert.Equal("Taken down: 1.", list.Said);
            await list.TakeDownAsync(Assert.Single(list.Shown));
            Assert.Equal("There was nothing left to take down.", list.Said);
            await list.LiftAsync(Assert.Single(list.Shown));
            Assert.Empty(list.Shown);
        });

        await using var db = h.CreateContext();
        Assert.False(await db.GymBars.IgnoreQueryFilters().AnyAsync());
        Assert.False(await db.BoulderComments.IgnoreQueryFilters().AnyAsync(c => c.UserId == author.Id));
    }

    [Fact]
    public async Task TheGymsPage_CountsOpenReports_ForItsTeamAlone()
    {
        using var h = new WallTestHarness();
        var (w, author, _) = await ReportedAsync(h);

        Assert.Matches("gym-team-count\"[^>]*>1<span[^>]*> open</span>", await GymAsync(h, w.Moderator, w));
        Assert.DoesNotContain(GymReports.Href(w.GymId), await GymAsync(h, author, w), StringComparison.Ordinal);
    }

    // Beside the delete cross for an admin, who may do both; a moderator deletes, a climber reports.
    [Theory]
    [InlineData("admin", 2, 1)]
    [InlineData("moderator", 0, 1)]
    [InlineData("climber", 0, 0)]
    public async Task OnABoulder_OnlyAnAdminIsOfferedToBar(string reader, int bars, int deletes)
    {
        using var h = new WallTestHarness();
        var (w, _, _) = await ReportedAsync(h);
        var who = reader switch { "admin" => w.Owner, "moderator" => w.Moderator, _ => await GymKit.AccountAsync(h, "climber") };
        var parameters = new Dictionary<string, object?> { ["GymId"] = w.GymId, ["BoulderId"] = w.BoulderId };

        var html = (await GymPageKit.RenderAsync<SectionBoulderPage>(h, who, $"gyms/{w.GymId}/boulders/{w.BoulderId}", parameters)).Html;

        // The boulder itself, which the moderator added, and Anna's comment.
        Assert.Equal(bars, html.Split(Bar).Length - 1);
        Assert.Equal(deletes, html.Split("aria-label=\"Delete comment\"").Length - 1);
    }

    private static async Task<(SectionWorld World, User Author, Guid Comment)> ReportedAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        var (anna, rita) = (await GymSectionNamesTests.PersonAsync(h, "Anna Berg"), await GymSectionNamesTests.PersonAsync(h, "Rita Reporter"));
        var comment = await new ClimberKit(h, anna).Comments.AddCommentAsync(w.BoulderId, "Anna says it stinks here");
        await GymSectionReportTests.FileAsync(h, rita, ReportTargetKind.Comment, comment.Id);
        return (w, anna, comment.Id);
    }

    private static Task<GymPageKit> ReportsAsync(WallTestHarness h, User who, SectionWorld w, Func<GymReports, Task>? act = null) =>
        GymPageKit.RenderAsync<GymReports>(
            h, who, $"gyms/{w.GymId}/reports", new() { ["GymId"] = w.GymId }, whileOpen: act is null ? null : kit => act(kit.The<GymReports>()));

    private static Task<GymPageKit> SettingsAsync(WallTestHarness h, User who, SectionWorld w, Func<GymBarred, Task>? act = null) =>
        GymPageKit.RenderAsync<GymSettings>(
            h, who, $"gyms/{w.GymId}/settings", new() { ["GymId"] = w.GymId }, whileOpen: act is null ? null : kit => act(kit.The<GymBarred>()));

    private static async Task<string> GymAsync(WallTestHarness h, User who, SectionWorld w) =>
        (await GymPageKit.RenderAsync<Blocwerk.Web.Components.Pages.Gyms.GymPage>(h, who, $"gyms/{w.GymId}", new() { ["GymId"] = w.GymId })).Html;
}
