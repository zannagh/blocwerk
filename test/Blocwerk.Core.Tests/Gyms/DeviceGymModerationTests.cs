// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Tests.ApiAnswers;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using static Blocwerk.Core.Tests.Gyms.DeviceSectionBoulderKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A gym's reports and bars on the companion app's routes.</summary>
public sealed class DeviceGymModerationTests
{
    [Fact]
    public async Task AModerator_ReadsAReportWithoutNames_AndRemovesTheComment()
    {
        using var h = new WallTestHarness();
        var (w, anna, commentId) = await ReportedAsync(h);
        var routes = ReportsAs(h, w.Moderator);

        var report = Assert.Single(await ListAsync(routes, w, null));

        Assert.Equal(("Cave", "Comment", commentId, "Offensive", "Open"), (report.SectionName, report.Kind, report.TargetId, report.Reason, report.Status));
        Assert.Contains("stinks here", report.Text, StringComparison.Ordinal);
        var sent = JsonSerializer.Serialize(report);
        Assert.All(new[] { "Anna", anna.Id.ToString() }, told => Assert.DoesNotContain(told, sent, StringComparison.OrdinalIgnoreCase));

        Assert.IsType<NoContentResult>(await routes.Remove(w.GymId, report.Id, default));

        Assert.Equal(0, (await ClimberKit.CountAsync(h, w.BoulderId)).Comments);
        Assert.Empty(await ListAsync(routes, w, "open"));
        Assert.Equal("Removed", Assert.Single(await ListAsync(routes, w, "all")).Status);
    }

    [Fact]
    public async Task Dismissing_LeavesTheComment_AndAReportThatIsNotThereIsA404()
    {
        using var h = new WallTestHarness();
        var (w, _, _) = await ReportedAsync(h);
        var routes = ReportsAs(h, w.Moderator);
        var report = Assert.Single(await ListAsync(routes, w, null));

        Assert.IsType<NoContentResult>(await routes.Dismiss(w.GymId, report.Id, default));

        Assert.Equal(1, (await ClimberKit.CountAsync(h, w.BoulderId)).Comments);
        Assert.Equal("Dismissed", Assert.Single(await ListAsync(routes, w, "all")).Status);
        Assert.Equal(404, Status(await routes.Dismiss(w.GymId, Guid.NewGuid(), default)));

        // Closed: the same again is a retry, the other outcome is refused and deletes nothing.
        Assert.IsType<NoContentResult>(await routes.Dismiss(w.GymId, report.Id, default));
        Assert.Equal(400, Status(await routes.Remove(w.GymId, report.Id, default)));
        Assert.Equal(1, (await ClimberKit.CountAsync(h, w.BoulderId)).Comments);
        Assert.Equal("Dismissed", Assert.Single(await ListAsync(routes, w, "all")).Status);
        Assert.Equal(400, Status(await routes.List(w.GymId, "closed", default)));
    }

    [Fact]
    public async Task Reports_AreForWhoRunsTheGym_AndBarsForItsAdmins()
    {
        using var h = new WallTestHarness();
        var (w, _, commentId) = await ReportedAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        var report = Assert.Single(await ListAsync(ReportsAs(h, w.Owner), w, null));
        var body = new DeviceGymBarRequest("Comment", commentId);

        Refused(GymReportService.NotAllowed, await ReportsAs(h, climber).List(w.GymId, null, default));
        Refused(GymReportService.NotAllowed, await ReportsAs(h, climber).Remove(w.GymId, report.Id, default));
        foreach (var who in new[] { climber, w.Moderator })
        {
            Refused(GymBarService.NotAllowed, await ReportsAs(h, who).Bar(w.GymId, report.Id, default));
            Refused(GymBarService.NotAllowed, await BarsAs(h, who).List(w.GymId, default));
            Refused(GymBarService.NotAllowed, await BarsAs(h, who).Bar(w.GymId, body, default));
        }

        Assert.Empty(await BarredAsync(h, w));
    }

    [Fact]
    public async Task AnAdmin_BarsByWhatSomebodyLeft_TakesItDown_AndLiftsTheBar()
    {
        using var h = new WallTestHarness();
        var (w, _, commentId) = await ReportedAsync(h);
        var routes = BarsAs(h, w.Owner);

        // The second time is answered like the first, so nobody learns that two things are by one person.
        Assert.IsType<NoContentResult>(await routes.Bar(w.GymId, new DeviceGymBarRequest("comment", commentId), default));
        Assert.IsType<NoContentResult>(await routes.Bar(w.GymId, new DeviceGymBarRequest("Comment", commentId), default));

        var bar = Assert.Single(await BarredAsync(h, w));
        Assert.Equal((null, "Comment"), (bar.Name, bar.FromKind));
        Assert.Equal(1, Ok<DeviceGymTakenDown>(await routes.TakeDown(w.GymId, bar.Id, default)).TakenDown);
        Assert.Equal(0, (await ClimberKit.CountAsync(h, w.BoulderId)).Comments);

        Assert.IsType<NoContentResult>(await routes.Lift(w.GymId, bar.Id, default));
        Assert.IsType<NoContentResult>(await routes.Lift(w.GymId, bar.Id, default));
        Assert.Empty(await BarredAsync(h, w));
        Assert.Equal(400, Status(await routes.TakeDown(w.GymId, bar.Id, default)));
    }

    [Fact]
    public async Task AnAdmin_BarsByAReport_AlsoOnceItIsClosed()
    {
        using var h = new WallTestHarness();
        var (w, _, _) = await ReportedAsync(h);
        var routes = ReportsAs(h, w.Owner);
        var report = Assert.Single(await ListAsync(routes, w, null));
        await routes.Remove(w.GymId, report.Id, default);

        Assert.IsType<NoContentResult>(await routes.Bar(w.GymId, report.Id, default));

        Assert.Single(await BarredAsync(h, w));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Person")]
    [InlineData("0")]
    public async Task ABar_NeedsSomethingThatStandsInASection(string? kind)
    {
        using var h = new WallTestHarness();
        var (w, _, commentId) = await ReportedAsync(h);
        var routes = BarsAs(h, w.Owner);

        Assert.Equal(400, Status(await routes.Bar(w.GymId, new DeviceGymBarRequest(kind, commentId), default)));
        Assert.Equal(400, Status(await routes.Bar(w.GymId, new DeviceGymBarRequest("Comment", null), default)));
        Assert.Equal(400, Status(await routes.Bar(w.GymId, new DeviceGymBarRequest("Comment", Guid.NewGuid()), default)));
        Assert.Empty(await BarredAsync(h, w));
    }

    [Fact]
    public async Task OverHttp_EveryRoute_AnswersAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (w, anna, commentId) = await ReportedAsync(h);
        var report = Assert.Single(await ListAsync(ReportsAs(h, w.Owner), w, null));
        var kept = await new ClimberKit(h, anna).Comments.AddCommentAsync(w.BoulderId, "And here");
        var other = await GymSectionReportTests.FileAsync(h, await GymKit.AccountAsync(h, "another"), ReportTargetKind.Comment, kept.Id);
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton<IGymReportService>(GymSectionReportTests.ReportsAs(h, w.Owner))
            .AddSingleton<IGymBarService>(GymBarTests.BarsAs(h, w.Owner)));
        var gym = $"/api/v1/gyms/{w.GymId}";

        await host.AnswersAsDescribedAsync("GET", $"{gym}/reports");
        await host.AnswersAsDescribedAsync("POST", $"{gym}/bars", $$"""{"kind":"Comment","targetId":"{{commentId}}"}""");
        await host.AnswersAsDescribedAsync("GET", $"{gym}/bars");
        await host.AnswersAsDescribedAsync("POST", $"{gym}/reports/{report.Id}/bar");
        await host.AnswersAsDescribedAsync("POST", $"{gym}/reports/{other.Id}/dismiss");
        await host.AnswersAsDescribedAsync("POST", $"{gym}/reports/{report.Id}/remove");
        var bar = Assert.Single(await BarredAsync(h, w));
        await host.AnswersAsDescribedAsync("POST", $"{gym}/bars/{bar.Id}/take-down");
        await host.AnswersAsDescribedAsync("DELETE", $"{gym}/bars/{bar.Id}");

        Assert.Empty(await BarredAsync(h, w));
    }

    // A gym with a comment by Anna, who does not show her name in gyms, reported by somebody else.
    private static async Task<(SectionWorld World, User Anna, Guid CommentId)> ReportedAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        var anna = await GymSectionNamesTests.PersonAsync(h, "Anna Berg");
        var comment = await new ClimberKit(h, anna).Comments.AddCommentAsync(w.BoulderId, "Anna says it stinks here");
        await GymSectionReportTests.FileAsync(h, await GymKit.AccountAsync(h, "reporter"), ReportTargetKind.Comment, comment.Id);
        return (w, anna, comment.Id);
    }

    private static DeviceGymReportsController ReportsAs(WallTestHarness h, User who) =>
        new(GymSectionReportTests.ReportsAs(h, who), GymBarTests.BarsAs(h, who));

    private static DeviceGymBarsController BarsAs(WallTestHarness h, User who) => new(GymBarTests.BarsAs(h, who));

    private static async Task<IReadOnlyList<DeviceGymReport>> ListAsync(DeviceGymReportsController routes, SectionWorld w, string? status) =>
        Ok<IReadOnlyList<DeviceGymReport>>(await routes.List(w.GymId, status, default));

    private static async Task<IReadOnlyList<DeviceGymBar>> BarredAsync(WallTestHarness h, SectionWorld w) =>
        Ok<IReadOnlyList<DeviceGymBar>>(await BarsAs(h, w.Owner).List(w.GymId, default));

    private static void Refused(string message, IActionResult result) =>
        Assert.Equal((403, message), (Status(result), Assert.IsType<ApiErrorResponse>(((ObjectResult)result).Value).Message));
}
