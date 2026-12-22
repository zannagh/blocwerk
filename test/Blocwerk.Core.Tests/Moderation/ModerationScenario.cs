// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Gyms;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>
/// The test wall with a plain member, a second wall admin and an app admin (a member of no wall), a boulder with a
/// comment by the member, and a second wall owned by somebody else where the wall admin is a plain member.
/// </summary>
internal sealed record ModerationScenario(
    User Member,
    User WallAdmin,
    User AppAdmin,
    Guid BoulderId,
    Guid CommentId,
    Guid OtherWallId,
    Guid OtherCommentId)
{
    public static async Task<ModerationScenario> SeedAsync(WallTestHarness h)
    {
        var holds = await h.SeedWallAsync(holdCount: 1);
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "B", null, [new BoulderHoldInput(holds[0].Id)]);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var wallAdmin = await h.AddMemberAsync("wall-admin@test", WallRole.Admin);

        await using var db = h.CreateContext();
        var appAdmin = new User { Identifier = "app-admin@test", DisplayName = "App Admin", Role = IdentityRole.Admin, TermsAcceptedAt = DateTimeOffset.UtcNow };
        var otherOwner = new User { Identifier = "other-owner@test", DisplayName = "Other Owner", TermsAcceptedAt = DateTimeOffset.UtcNow };
        var otherWall = new Wall { Name = "Other Wall", OwnerId = otherOwner.Id, Photo = [1], PhotoContentType = "image/jpeg" };
        var otherBoulder = new Boulder { WallId = otherWall.Id, Name = "Elsewhere", CreatedByUserId = otherOwner.Id };
        var comment = new BoulderComment { BoulderId = boulder.Id, UserId = member.Id, Text = "rude words" };
        var otherComment = new BoulderComment { BoulderId = otherBoulder.Id, UserId = otherOwner.Id, Text = "other wall" };
        db.AddRange(appAdmin, otherOwner, otherWall, otherBoulder, comment, otherComment);
        db.WallMembers.Add(new WallMember { WallId = otherWall.Id, UserId = otherOwner.Id, Role = WallRole.Admin });
        db.WallMembers.Add(new WallMember { WallId = otherWall.Id, UserId = wallAdmin.Id, Role = WallRole.Member });
        await db.SaveChangesAsync();

        return new ModerationScenario(member, wallAdmin, appAdmin, boulder.Id, comment.Id, otherWall.Id, otherComment.Id);
    }

    public static CommentService Comments(WallTestHarness h) =>
        new(h.DbContextFactory, h.CurrentUser, h.ActivityLog, NullLogger<CommentService>.Instance);

    public static ContentReportService Reports(WallTestHarness h, IPushNotificationService? push = null, IEmailSender? mail = null) =>
        new(
            h.DbContextFactory,
            h.CurrentUser,
            Comments(h),
            h.BetaVideoService,
            h.WallImageService,
            GymKit.ServiceWith(h, h.CurrentUser, PublicWallsSwitch.On),
            NullLogger<ContentReportService>.Instance,
            push,
            mail);

    public static ContentReportRequest About(Guid commentId, ReportReason reason = ReportReason.Offensive, string? note = null) =>
        new(ReportTargetKind.Comment, commentId, null, reason, note);
}
