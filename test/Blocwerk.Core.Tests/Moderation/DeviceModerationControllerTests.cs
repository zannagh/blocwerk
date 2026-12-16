// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>How the app's report and moderation routes answer: the roles, the wall boundary and the refusals.</summary>
public sealed class DeviceModerationControllerTests
{
    [Fact]
    public async Task DeleteComment_AdminDeletes_MemberIs403_AnotherWallIs404()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var ownersComment = await ContentReportFilingTests.CommentByAsync(h, s.BoulderId, h.Owner.Id);

        h.ActingUser = s.Member;
        AssertStatus(StatusCodes.Status403Forbidden, await WallController(h).DeleteComment(h.WallId, ownersComment, default));

        h.ActingUser = s.WallAdmin;
        AssertStatus(StatusCodes.Status404NotFound, await WallController(h).DeleteComment(h.WallId, s.OtherCommentId, default));
        AssertStatus(StatusCodes.Status403Forbidden, await WallController(h).DeleteComment(s.OtherWallId, s.OtherCommentId, default));
        Assert.IsType<NoContentResult>(await WallController(h).DeleteComment(h.WallId, ownersComment, default));

        h.ActingUser = s.AppAdmin;
        Assert.IsType<NotFoundResult>(await WallController(h).DeleteComment(s.OtherWallId, s.OtherCommentId, default));
    }

    [Fact]
    public async Task TheWallQueue_IsForItsAdmins_AndTheInstallationQueueForAppAdmins()
    {
        using var h = new WallTestHarness();
        using var f = RunnerFixture.WithoutWall(h);
        var s = await ModerationScenario.SeedAsync(h);
        h.ActingUser = h.Owner;
        await ModerationScenario.Reports(h).FileAsync(ModerationScenario.About(s.CommentId));

        h.ActingUser = s.Member;
        AssertStatus(StatusCodes.Status403Forbidden, await WallController(h).List(h.WallId, null, default));
        AssertStatus(StatusCodes.Status403Forbidden, await AdminController(h, f.Queue).List(null, default));

        h.ActingUser = s.WallAdmin;
        var listed = Assert.IsType<OkObjectResult>(await WallController(h).List(h.WallId, "open", default));
        var report = Assert.Single(Assert.IsAssignableFrom<IEnumerable<DeviceContentReport>>(listed.Value));
        Assert.Equal(("Comment", "Offensive", "Open", (Guid?)null), (report.Kind, report.Reason, report.Status, report.ReporterId));
        AssertStatus(StatusCodes.Status400BadRequest, await WallController(h).List(h.WallId, "closed", default));

        h.ActingUser = s.AppAdmin;
        var all = Assert.IsType<OkObjectResult>(await AdminController(h, f.Queue).List("all", default));
        Assert.Equal(h.Owner.Id, Assert.Single(Assert.IsAssignableFrom<IEnumerable<DeviceContentReport>>(all.Value)).ReporterId);
        Assert.IsType<NoContentResult>(await AdminController(h, f.Queue).Suspend(s.Member.Id, default));
        AssertStatus(StatusCodes.Status400BadRequest, await AdminController(h, f.Queue).Suspend(s.AppAdmin.Id, default));
        AssertStatus(StatusCodes.Status404NotFound, await AdminController(h, f.Queue).Unsuspend(Guid.NewGuid(), default));
    }

    [Fact]
    public async Task File_RefusesABadBody_AndAnswersTheLimitWith429()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        h.ActingUser = h.Owner;

        AssertStatus(StatusCodes.Status400BadRequest, await ReportsController(ModerationScenario.Reports(h)).Create(new DeviceReportRequest { Kind = "Comment", TargetId = s.CommentId, Reason = "3" }, default));
        AssertStatus(StatusCodes.Status400BadRequest, await ReportsController(ModerationScenario.Reports(h)).Create(null, default));
        var filed = Assert.IsType<ObjectResult>(await ReportsController(ModerationScenario.Reports(h)).Create(new DeviceReportRequest { Kind = "comment", TargetId = s.CommentId, Reason = "spam" }, default));
        Assert.Equal(StatusCodes.Status201Created, filed.StatusCode);
        AssertStatus(StatusCodes.Status404NotFound, await ReportsController(ModerationScenario.Reports(h)).Create(new DeviceReportRequest { Kind = "Comment", TargetId = s.OtherCommentId, Reason = "Spam" }, default));

        var limited = Substitute.For<IContentReportService>();
        limited.FileAsync(Arg.Any<ContentReportRequest>(), Arg.Any<CancellationToken>()).Returns<Task<Entities.ContentReport>>(_ => throw new ContentReportLimitException());
        AssertStatus(StatusCodes.Status429TooManyRequests, await ReportsController(limited).Create(new DeviceReportRequest { Kind = "Boulder", TargetId = s.BoulderId, Reason = nameof(ReportReason.Other) }, default));
    }

    private static void AssertStatus(int status, IActionResult result) =>
        Assert.Equal(status, Assert.IsType<ObjectResult>(result).StatusCode);

    private static DeviceWallModerationController WallController(WallTestHarness h) =>
        WithContext(new DeviceWallModerationController(h.DbContextFactory, h.CurrentUser, ModerationScenario.Reports(h), ModerationScenario.Comments(h)));

    private static DeviceAdminModerationController AdminController(WallTestHarness h, Runners.GpuJobQueue queue) =>
        WithContext(new DeviceAdminModerationController(
            ModerationScenario.Reports(h),
            new UserSuspensionService(h.DbContextFactory, h.CurrentUser, Microsoft.Extensions.Logging.Abstractions.NullLogger<UserSuspensionService>.Instance, queue)));

    private static DeviceReportsController ReportsController(IContentReportService reports) => WithContext(new DeviceReportsController(reports));

    private static T WithContext<T>(T controller)
        where T : ControllerBase
    {
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } };
        return controller;
    }
}
