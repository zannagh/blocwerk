// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net.Http.Headers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.DeviceWrites;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>
/// The server refuses a comment or a beta clip from an account that has not agreed to the community rules (403,
/// <c>terms-not-accepted</c>), and takes it once the account has. Reads, other member writes, admin writes and a kiosk session
/// are not affected.
/// </summary>
public sealed class TermsEnforcementTests
{
    private static readonly byte[] Clip = [0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70];

    [Fact]
    public async Task AComment_IsRefusedBeforeAgreement_AndPostedAfter()
    {
        using var h = new WallTestHarness();
        var boulder = await SeedAsync(h);
        h.ActingUser = await MemberAsync(h, agreed: false);
        var body = new AddCommentRequest { BoulderId = boulder, Text = "Nice heel", ClientRequestId = Guid.NewGuid() };

        AssertTermsRefusal(await Marks(h).AddComment(body));
        Assert.Empty(await Comments(h, boulder));

        h.ActingUser.TermsAcceptedAt = DateTimeOffset.UtcNow;
        Assert.True(Assert.IsType<OfflineActionResponse>(Assert.IsType<OkObjectResult>(await Marks(h).AddComment(body)).Value).Applied);
        Assert.Single(await Comments(h, boulder));
    }

    [Fact]
    public async Task ABetaClip_IsRefusedBeforeAgreement_NothingIsStored_AndTheRetryWorksAfter()
    {
        using var h = new WallTestHarness();
        var boulder = await SeedAsync(h);
        h.ActingUser = await MemberAsync(h, agreed: false);
        var key = Guid.NewGuid();

        AssertTermsRefusal(await Upload(h, boulder, key));
        await using (var db = h.CreateContext())
        {
            Assert.Empty(await db.BetaVideos.ToListAsync());
        }

        h.ActingUser.TermsAcceptedAt = DateTimeOffset.UtcNow;
        Assert.IsType<OkObjectResult>(await Upload(h, boulder, key));
        await using var after = h.CreateContext();
        Assert.Single(await after.BetaVideos.ToListAsync());
    }

    [Fact]
    public async Task Reads_AndOtherMemberWrites_AreNotGated_ForAnAccountThatHasNotAgreed()
    {
        using var h = new WallTestHarness();
        var boulder = await SeedAsync(h);
        h.ActingUser = await MemberAsync(h, agreed: false);

        var videos = Assert.IsType<OkObjectResult>(await Videos(h).List(h.WallId, boulder));
        Assert.Empty(Assert.IsType<List<DeviceBetaVideoResponse>>(videos.Value));
        Assert.Empty(await Comments(h, boulder));
        var rating = await Marks(h).SetRating(new SetRatingRequest { BoulderId = boulder, Stars = 4 });
        Assert.True(Assert.IsType<OfflineActionResponse>(Assert.IsType<OkObjectResult>(rating).Value).Applied);
    }

    [Fact]
    public async Task AnAdminWrite_IsNotGated_ForAnAdminWhoHasNotAgreed()
    {
        using var h = new WallTestHarness();
        await SeedAsync(h);
        h.Owner.TermsAcceptedAt = null;

        await h.WallImageService.EnsureCanUploadAsync(h.WallId, h.Owner.Id);
    }

    [Fact]
    public async Task AKioskSession_KeepsPosting_WhateverTheActing_AccountHasAgreedTo()
    {
        using var h = new WallTestHarness();
        var boulder = await SeedAsync(h);
        h.ActingUser = await MemberAsync(h, agreed: false);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(h.WallId);
        var comments = new CommentService(h.DbContextFactory, h.CurrentUser, h.ActivityLog, NullLogger<CommentService>.Instance, null, kiosk);

        await comments.AddCommentAsync(boulder, "From the tablet");

        Assert.Single(await Comments(h, boulder));
    }

    [Fact]
    public async Task TheService_ThrowsTheTypedRefusal_WithTheStableCode()
    {
        using var h = new WallTestHarness();
        var boulder = await SeedAsync(h);
        h.ActingUser = await MemberAsync(h, agreed: false);
        var comments = new CommentService(h.DbContextFactory, h.CurrentUser, h.ActivityLog, NullLogger<CommentService>.Instance);

        var ex = await Assert.ThrowsAsync<TermsNotAcceptedException>(() => comments.AddCommentAsync(boulder, "hi"));

        Assert.Equal("Agree to the community rules to post.", ex.Message);
        Assert.Equal("terms-not-accepted", TermsNotAcceptedException.Code);
    }

    private static void AssertTermsRefusal(IActionResult result)
    {
        var refused = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, refused.StatusCode);
        var error = Assert.IsType<OfflineActionError>(refused.Value);
        Assert.Equal("terms-not-accepted", error.Code);
        Assert.Equal(TermsNotAcceptedException.Refusal, error.Message);
        Assert.False(error.Permanent);
    }

    private static async Task<List<Entities.BoulderComment>> Comments(WallTestHarness h, Guid boulder)
    {
        await using var db = h.CreateContext();
        return await db.BoulderComments.Where(c => c.BoulderId == boulder).ToListAsync();
    }

    private static async Task<Guid> SeedAsync(WallTestHarness h)
    {
        await h.SeedWallAsync(holdCount: 0);
        return await VisitFixture.SeedBoulderAsync(h, h.WallId);
    }

    private static async Task<Entities.User> MemberAsync(WallTestHarness h, bool agreed)
    {
        var member = await h.AddMemberAsync("member@test", Enums.WallRole.Member);
        member.TermsAcceptedAt = agreed ? DateTimeOffset.UtcNow : null;
        return member;
    }

    private static ControllerContext DeviceContext() => new() { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } };

    private static MeBoulderMarksController Marks(WallTestHarness h) =>
        new(
            h.FeedbackService,
            new Core.Services.Projects.BoulderProjectService(h.DbContextFactory, h.CurrentUser, Substitute.For<IKioskContext>(), h.FeedbackService, NullLogger<Core.Services.Projects.BoulderProjectService>.Instance),
            new CommentService(h.DbContextFactory, h.CurrentUser, h.ActivityLog, NullLogger<CommentService>.Instance))
        {
            ControllerContext = DeviceContext(),
        };

    private static DeviceBetaVideosController Videos(WallTestHarness h) =>
        new(h.BoulderService, h.BetaVideoService, h.CurrentUser, new DeviceWriteReceiptService(h.DbContextFactory))
        {
            ControllerContext = DeviceContext(),
        };

    private static Task<IActionResult> Upload(WallTestHarness h, Guid boulder, Guid key)
    {
        var settings = new BlocwerkSettings();
        var controller = Videos(h);
        using var content = new MultipartFormDataContent();
        var part = new ByteArrayContent(Clip);
        part.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
        content.Add(part, "file", "beta.mp4");
        var body = new MemoryStream();
        content.CopyTo(body, null, CancellationToken.None);
        body.Position = 0;
        controller.Request.Body = body;
        controller.Request.ContentType = content.Headers.ContentType!.ToString();
        controller.Request.ContentLength = body.Length;
        var quota = new BetaVideoQuota(h.DbContextFactory, h.CurrentUser, settings);
        return controller.Upload(h.WallId, boulder, key, h.BetaStorage, quota, settings, NullLoggerFactory.Instance, default);
    }
}
