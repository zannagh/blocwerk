// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Tests.Grades;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Core.Tests.Public;

namespace Blocwerk.Core.Tests.Attention;

/// <summary>
/// One of everything that waits: on a public wall (owner its admin, a member its setter) a request to join, a report,
/// an update and a disputed grade; for the installation a gym suggestion, a claim, a wall request, a product, a training
/// photo and a newly opened gym.
/// </summary>
internal sealed record AttentionWorld(GradeVoteScenario Grades, User Owner, User Setter, User Member, User Admin, Guid NewGymId)
{
    public static async Task<AttentionWorld> SeedAsync(WallTestHarness h)
    {
        var grades = await GradeVoteScenario.SeedAsync(h);
        var climber = await grades.ClimberAsync("climber");
        await grades.VoteAsync(climber, "6B");
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        var admin = await GymKit.AccountAsync(h, "admin", appAdmin: true);
        var stranger = await GymKit.AccountAsync(h, "stranger");
        var member = await h.AddMemberAsync("member", WallRole.Member);
        var (claimed, _) = await GymKit.GymAsync(h, "Claimed");
        var (opened, _) = await GymKit.GymAsync(h, "Fresh");
        await SeedWaitingAsync(h, stranger, member, claimed);
        return new AttentionWorld(grades, h.Owner, grades.Setter, member, admin, opened);
    }

    private static async Task SeedWaitingAsync(WallTestHarness h, User stranger, User member, Guid claimedGym)
    {
        await using var db = h.CreateContext();

        // The claimed gym is an old one: only the other is newly opened.
        var old = await db.Gyms.FindAsync(claimedGym);
        old!.LookedAtAt = DateTimeOffset.UtcNow;
        db.WallAccessRequests.Add(new WallAccessRequest { WallId = h.WallId, UserId = stranger.Id, Note = "Tuesdays." });
        db.ContentReports.Add(new ContentReport
        {
            WallId = h.WallId, ReporterId = stranger.Id, TargetKind = ReportTargetKind.Boulder, TargetId = Guid.NewGuid(),
            TargetUserId = member.Id, Reason = ReportReason.Spam,
        });
        db.WallRefreshes.Add(new WallRefresh { WallId = h.WallId, CreatedByUserId = h.Owner.Id, Status = WallRefreshStatus.ReadyToApply });
        db.GymRequests.Add(new GymRequest
        {
            UserId = stranger.Id, Name = "Quarzkeller", Address = "Musterweg 4, Grauental", Reason = "It is open.",
        });
        db.GymClaims.Add(new GymClaim { UserId = stranger.Id, GymId = claimedGym, Reason = "I run it." });
        db.WallRequests.Add(new WallRequest { UserId = stranger.Id, Reason = "One more." });
        var maker = new HoldManufacturer { Name = "Kieselform" };
        db.HoldManufacturers.Add(maker);
        db.HoldProducts.Add(new HoldProduct
        {
            ManufacturerId = maker.Id, Name = "Sloper M", CreatedByUserId = stranger.Id, Approval = HoldApproval.Waiting,
        });
        var project = new TrainingProject { OwnerUserId = stranger.Id, Title = "Garage", RightsDetail = "Mine" };
        db.TrainingProjects.Add(project);
        db.TrainingBundles.Add(new TrainingBundle { ProjectId = project.Id, Version = 1, File = "garage.zip" });
        await db.SaveChangesAsync();
    }
}
