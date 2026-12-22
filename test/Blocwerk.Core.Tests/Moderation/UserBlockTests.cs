// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>
/// A block hides the blocked person's comments, beta videos and activity entries from the blocker only, skips the
/// blocker in the pushes the blocked person causes, and files a report only the app admins see.
/// </summary>
public sealed class UserBlockTests
{
    private static readonly byte[] Clip = [0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70];

    [Fact]
    public async Task ABlockedPersonsComments_AreHiddenFromTheBlocker_ButNotFromOthers_UntilUnblocked()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var comments = SessionComments(h);
        var blocks = Blocks(h);

        h.ActingUser = h.Owner;
        await blocks.BlockAsync(s.Member.Id);
        var (blockerSees, blockerCount) = await comments.GetCommentsAsync(s.BoulderId);
        Assert.DoesNotContain(blockerSees, c => c.Id == s.CommentId);
        Assert.Equal(0, blockerCount);

        h.ActingUser = s.WallAdmin;
        Assert.Contains((await comments.GetCommentsAsync(s.BoulderId)).Items, c => c.Id == s.CommentId);

        h.ActingUser = h.Owner;
        await blocks.UnblockAsync(s.Member.Id);
        Assert.Contains((await comments.GetCommentsAsync(s.BoulderId)).Items, c => c.Id == s.CommentId);
    }

    [Fact]
    public async Task ABlockedPersonsBetaVideosAndActivity_AreHiddenFromTheBlocker_ButNotFromOthers()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        h.ActingUser = s.Member;
        await h.BetaVideoService.AddVideoAsync(s.BoulderId, Clip, "video/mp4", null, "member.mp4");
        await using var db = h.CreateContext();
        db.ActivityLog.Add(new ActivityLogEntry { WallId = h.WallId, BoulderId = s.BoulderId, UserId = s.Member.Id, Type = ActivityType.CommentAdded });
        await db.SaveChangesAsync();

        h.ActingUser = h.Owner;
        await Blocks(h).BlockAsync(s.Member.Id);

        db.CurrentUserId = h.Owner.Id;
        Assert.Empty(await db.BetaVideos.Where(v => v.UploadedByUserId == s.Member.Id).ToListAsync());
        Assert.Empty(await db.ActivityLog.Where(a => a.UserId == s.Member.Id).ToListAsync());

        db.CurrentUserId = s.WallAdmin.Id;
        Assert.NotEmpty(await db.BetaVideos.Where(v => v.UploadedByUserId == s.Member.Id).ToListAsync());
        Assert.NotEmpty(await db.ActivityLog.Where(a => a.UserId == s.Member.Id).ToListAsync());
    }

    [Fact]
    public async Task ABlock_FilesOneReportForTheAppAdminsOnly_AndIsListed()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var blocks = Blocks(h);

        h.ActingUser = h.Owner;
        await blocks.BlockAsync(s.Member.Id);
        await blocks.BlockAsync(s.Member.Id);
        var listed = Assert.Single(await blocks.ListAsync());
        Assert.Equal(s.Member.Id, listed.UserId);
        Assert.Equal(s.Member.Name, listed.Name);

        h.ActingUser = s.AppAdmin;
        var report = Assert.Single(await ModerationScenario.Reports(h).ListAsync(null, openOnly: true));
        Assert.Equal(ReportReason.Blocked, report.Reason);
        Assert.Equal(s.Member.Id, report.TargetUserId);

        h.ActingUser = s.WallAdmin;
        Assert.Empty(await ModerationScenario.Reports(h).ListAsync(h.WallId, openOnly: true));
    }

    [Fact]
    public async Task Blocking_Yourself_OrSomeoneYouShareNoWallWith_IsRefused_AndBlockedIsNoReasonToPick()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var blocks = Blocks(h);

        h.ActingUser = s.Member;
        var own = await Assert.ThrowsAsync<UserFacingException>(() => blocks.BlockAsync(s.Member.Id));
        Assert.Equal(UserBlockService.OwnBlockMessage, own.Message);
        var stranger = await Assert.ThrowsAsync<InvalidOperationException>(() => blocks.BlockAsync(s.AppAdmin.Id));
        Assert.Equal("User not found", stranger.Message);

        h.ActingUser = h.Owner;
        await Assert.ThrowsAsync<UserFacingException>(() =>
            ModerationScenario.Reports(h).FileAsync(ModerationScenario.About(s.CommentId, ReportReason.Blocked)));
        Assert.Empty(await blocks.ListAsync());
    }

    [Fact]
    public async Task PushesCausedByABlockedPerson_SkipTheBlocker()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        h.ActingUser = h.Owner;
        await Blocks(h).BlockAsync(s.Member.Id);

        await using var db = h.CreateContext();
        var wall = await PushNotificationService.WallMemberIdsAsync(db, h.WallId, s.Member.Id);
        Assert.DoesNotContain(h.Owner.Id, wall);
        Assert.Contains(s.WallAdmin.Id, wall);

        // The owner created the boulder, so a comment on it would reach them, but not from someone they blocked.
        Assert.DoesNotContain(h.Owner.Id, await PushNotificationService.BoulderTargetRecipientsAsync(db, s.BoulderId, s.Member.Id));
        Assert.Contains(h.Owner.Id, await PushNotificationService.BoulderTargetRecipientsAsync(db, s.BoulderId, s.WallAdmin.Id));
    }

    [Fact]
    public async Task BlockingSeveralPeople_SendsTheAppAdminsOneNoticeAnHour_AndListsEveryBlock()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var third = await h.AddMemberAsync("third@test", WallRole.Member);
        var push = Substitute.For<IPushNotificationService>();
        var blocks = Blocks(h, push);

        h.ActingUser = h.Owner;
        await blocks.BlockAsync(s.Member.Id);
        await blocks.BlockAsync(s.WallAdmin.Id);
        await push.ReceivedWithAnyArgs(1).NotifyContentReportedAsync(default, default!, default!);

        // Blocks of an earlier hour do not hold the next notice back.
        await using (var db = h.CreateContext())
        {
            await db.ContentReports.ExecuteUpdateAsync(u => u.SetProperty(r => r.CreatedAt, DateTimeOffset.UtcNow.AddHours(-2)));
        }

        await blocks.BlockAsync(third.Id);
        await push.ReceivedWithAnyArgs(2).NotifyContentReportedAsync(default, default!, default!);

        h.ActingUser = s.AppAdmin;
        Assert.Equal(3, (await ModerationScenario.Reports(h).ListAsync(null, openOnly: true)).Count);
    }

    /// <summary>The block is stored by then, and blocking again files nothing, so the admins would never hear of it.</summary>
    [Fact]
    public async Task ABlock_IsReported_AlsoWhenTheConnectionBreaksOffRightAfterItIsStored()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        using var connection = new CancellationTokenSource();
        var push = Substitute.For<IPushNotificationService>();
        var blocks = new UserBlockService(
            new SessionUserContextFactory(h), h.CurrentUser, ModerationScenario.Reports(h, push), new HangsUpWhenLogged(connection));

        h.ActingUser = h.Owner;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => blocks.BlockAsync(s.Member.Id, connection.Token));

        await push.ReceivedWithAnyArgs(1).NotifyContentReportedAsync(default, default!, default!);
        h.ActingUser = s.AppAdmin;
        Assert.Single(await ModerationScenario.Reports(h).ListAsync(null, openOnly: true));
    }

    private static UserBlockService Blocks(WallTestHarness h, IPushNotificationService? push = null) =>
        new(new SessionUserContextFactory(h), h.CurrentUser, ModerationScenario.Reports(h, push), NullLogger<UserBlockService>.Instance);

    private static CommentService SessionComments(WallTestHarness h) =>
        new(new SessionUserContextFactory(h), h.CurrentUser, h.ActivityLog, NullLogger<CommentService>.Instance);

    // The service logs the block right after it stored it: that is the moment the connection goes.
    private sealed class HangsUpWhenLogged(CancellationTokenSource connection) : ILogger<UserBlockService>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            connection.Cancel();
    }
}
