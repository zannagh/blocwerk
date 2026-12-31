// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Moderation;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Reporting a gym: who may, who is told, who reads it, and what an app admin does with it.</summary>
public sealed class GymReportTests
{
    [Fact]
    public async Task AReportOnAGym_GoesToTheAppAdminsAlone_AndRemovingItHidesTheGym()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var (gymId, owner) = await GymKit.GymAsync(h);
        await GymKit.PutWallIntoAsync(h, gymId);
        var push = Substitute.For<IPushNotificationService>();
        var mail = Substitute.For<IEmailSender>();
        mail.IsConfigured.Returns(true);
        h.ActingUser = s.Member;

        var report = await ModerationScenario.Reports(h, push, mail).FileAsync(About(gymId));

        Assert.Equal((null, gymId, true, null), (report.WallId, report.GymId, report.AppAdminsOnly, report.TargetUserId));
        await push.Received(1).NotifyGymReportedAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { s.AppAdmin.Id })));
        await push.DidNotReceiveWithAnyArgs().NotifyContentReportedAsync(default, default!, default!);
        await mail.Received(1).SendAsync(
            Arg.Any<string>(), "Blocwerk report: Gym Blockhaus", Arg.Any<string>(), Arg.Is<string?>(text => text!.Contains("Only app admins see it.")), Arg.Any<CancellationToken>());

        // Not in the queue of the gym's wall, and not closed from there; the gym's owner reads no queue at all.
        h.ActingUser = h.Owner;
        Assert.Empty(await ModerationScenario.Reports(h).ListAsync(h.WallId, openOnly: true));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ModerationScenario.Reports(h).RemoveAsync(h.WallId, report.Id));
        h.ActingUser = owner;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ModerationScenario.Reports(h).ListAsync(null, openOnly: true));

        h.ActingUser = s.AppAdmin;
        var view = Assert.Single(await ModerationScenario.Reports(h).ListAsync(null, openOnly: true));
        Assert.Equal((Guid.Empty, "Blockhaus", gymId, "Blockhaus | Musterstr. 1, Freiburg"), (view.WallId, view.WallName, view.GymId, view.Snapshot));
        await ModerationScenario.Reports(h).RemoveAsync(null, report.Id);
        await using var db = h.CreateContext();
        Assert.True(await db.Gyms.Where(g => g.Id == gymId).Select(g => g.IsHidden).SingleAsync());
        Assert.Equal(ReportStatus.Removed, await db.ContentReports.Select(r => r.Status).SingleAsync());
    }

    [Fact]
    public async Task DismissingAReport_LeavesTheGym()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var (gymId, _) = await GymKit.GymAsync(h);
        h.ActingUser = s.Member;
        var report = await ModerationScenario.Reports(h).FileAsync(About(gymId));

        h.ActingUser = s.AppAdmin;
        await ModerationScenario.Reports(h).DismissAsync(null, report.Id);

        await using var db = h.CreateContext();
        Assert.False(await db.Gyms.Where(g => g.Id == gymId).Select(g => g.IsHidden).SingleAsync());
    }

    [Fact]
    public async Task TheOwnGym_AHiddenOne_AndOneThatIsNotThere_CannotBeReported_AndADeletedGymTakesItsReportsAlong()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var (gymId, owner) = await GymKit.GymAsync(h);
        var (hidden, _) = await GymKit.GymAsync(h, "Keller");
        var root = GymKit.ServiceAs(h, s.AppAdmin);
        await root.SetHiddenAsync(hidden, true);

        h.ActingUser = owner;
        Assert.Equal(
            ContentReportService.OwnContentMessage,
            (await Assert.ThrowsAsync<UserFacingException>(() => ModerationScenario.Reports(h).FileAsync(About(gymId)))).Message);

        h.ActingUser = s.Member;
        foreach (var missing in new[] { hidden, Guid.NewGuid() })
        {
            Assert.Equal(
                "Content not found",
                (await Assert.ThrowsAsync<InvalidOperationException>(() => ModerationScenario.Reports(h).FileAsync(About(missing)))).Message);
        }

        await ModerationScenario.Reports(h).FileAsync(About(gymId));
        await ModerationScenario.Reports(h).FileAsync(ModerationScenario.About(await OtherCommentAsync(h, s)));
        await root.SetHiddenAsync(gymId, true);
        await root.DeleteAsync(gymId, "Blockhaus");

        await using var db = h.CreateContext();
        Assert.Equal(ReportTargetKind.Comment, (await db.ContentReports.SingleAsync()).TargetKind);
    }

    [Fact]
    public async Task TheGymPage_OffersTheReport_ToOthersOnly()
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h);
        var sam = await GymKit.AccountAsync(h, "sam");

        Assert.Contains("More actions for this gym", await PageAsync(h, sam, gymId), StringComparison.Ordinal);
        Assert.DoesNotContain("More actions for this gym", await PageAsync(h, owner, gymId), StringComparison.Ordinal);
    }

    private static ContentReportRequest About(Guid gymId) => new(ReportTargetKind.Gym, gymId, null, ReportReason.Spam, null);

    private static async Task<string> PageAsync(WallTestHarness h, User who, Guid gymId) =>
        (await GymPageKit.RenderAsync<Blocwerk.Web.Components.Pages.Gyms.GymPage>(
            h, who, $"gyms/{gymId}", new() { [nameof(Blocwerk.Web.Components.Pages.Gyms.GymPage.GymId)] = gymId })).Html;

    // A comment of the wall's admin, which the member may report.
    private static async Task<Guid> OtherCommentAsync(WallTestHarness h, ModerationScenario s)
    {
        await using var db = h.CreateContext();
        var comment = new BoulderComment { BoulderId = s.BoulderId, UserId = s.WallAdmin.Id, Text = "hm" };
        db.Add(comment);
        await db.SaveChangesAsync();
        return comment.Id;
    }
}
