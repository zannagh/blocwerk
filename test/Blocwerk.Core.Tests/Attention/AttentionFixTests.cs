// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Attention;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Tests.Grades;
using Blocwerk.Core.Tests.Gyms;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Attention;

/// <summary>Only what can still be answered is listed, and nothing is approved unseen.</summary>
public sealed class AttentionFixTests
{
    [Theory]
    [InlineData("open", 1)]
    [InlineData("taken down", 0)]
    [InlineData("closed section", 0)]
    [InlineData("archived", 0)]
    public async Task ADisputedGrade_InAGymsSection_WaitsOnlyWhileItCanBeAnswered(string state, int expected)
    {
        using var h = new WallTestHarness();
        var (scenario, admin) = await SectionDisputeAsync(h, state);

        var kinds = await AttentionKit.KindsAsync(h, admin);

        Assert.Equal(expected, kinds.Count(k => k == AttentionKind.DisputedGrade));
        Assert.NotEqual(Guid.Empty, scenario.BoulderId);
    }

    [Fact]
    public async Task ADisputedGradeInASection_NamesItsGym_ForTheAppsRoute()
    {
        using var h = new WallTestHarness();
        var (_, admin) = await SectionDisputeAsync(h, "open");

        var entry = (await AttentionKit.As(h, admin).ListAsync()).Entries.Single(e => e.Kind == AttentionKind.DisputedGrade);

        await using var db = h.CreateContext();
        var wall = await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == entry.WallId);
        Assert.NotNull(entry.GymId);
        Assert.Equal(wall.GymId, entry.GymId);
    }

    [Fact]
    public async Task GymStaff_SeeTheReportsOfTheirSections_WithoutNames_AndNobodyElseDoes()
    {
        using var h = new WallTestHarness();
        var (scenario, admin) = await SectionDisputeAsync(h, "open");
        var (_, stranger) = await GymKit.GymAsync(h, "Another gym");
        await using (var db = h.CreateContext())
        {
            db.ContentReports.Add(new ContentReport
            {
                WallId = h.WallId, ReporterId = stranger.Id, TargetKind = ReportTargetKind.Boulder, TargetId = scenario.BoulderId,
                TargetUserId = scenario.Setter.Id, Reason = ReportReason.Spam,
            });
            await db.SaveChangesAsync();
        }

        Assert.Contains(AttentionKind.Report, await AttentionKit.KindsAsync(h, admin));
        var report = (await AttentionKit.As(h, admin).ListAsync()).Entries.Single(e => e.Kind == AttentionKind.Report);
        Assert.EndsWith("/reports", report.Link);
        Assert.DoesNotContain("about", report.Detail);
        Assert.DoesNotContain(AttentionKind.Report, await AttentionKit.KindsAsync(h, stranger));
    }

    [Fact]
    public async Task MoreReportsThanTheListHolds_ShowsTheOldest_AndCountsTheRest()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var admin = await GymKit.AccountAsync(h, "admin", appAdmin: true);
        var start = DateTimeOffset.UtcNow.AddDays(-1);
        await using (var db = h.CreateContext())
        {
            for (var i = 0; i < 205; i++)
            {
                db.ContentReports.Add(new ContentReport
                {
                    WallId = h.WallId, ReporterId = h.Owner.Id, TargetKind = ReportTargetKind.Boulder, TargetId = Guid.NewGuid(),
                    Reason = ReportReason.Spam, CreatedAt = start.AddMinutes(i),
                });
            }

            await db.SaveChangesAsync();
        }

        var service = AttentionKit.As(h, admin);
        var list = await service.ListAsync();

        Assert.Equal(200, list.Entries.Count);
        Assert.Equal(5, list.MoreReports);
        Assert.Equal(start, list.Entries[0].At);
        Assert.Equal(await service.CountAsync(), list.Count);
    }

    [Fact]
    public async Task AProposedProductChange_HasNoOneTapAnswer_AndShowsNoPicture()
    {
        using var h = new WallTestHarness();
        var world = await AttentionWorld.SeedAsync(h);
        await using (var db = h.CreateContext())
        {
            var product = db.HoldProducts.Single();
            product.Approval = HoldApproval.Approved;
            product.ProposalApproval = HoldApproval.Waiting;
            product.ProposedName = "Sloper L";
            await db.SaveChangesAsync();
        }

        var entry = (await AttentionKit.As(h, world.Admin).ListAsync()).Entries.Single(e => e.Kind == AttentionKind.HoldProduct);

        Assert.Empty(entry.Answers);
        Assert.Equal("A change to this product waits", entry.Detail);
        Assert.Equal("Open hold products", entry.LinkText);
    }

    [Fact]
    public async Task InTheVScale_TwoGradesThatReadTheSame_AreToldApart()
    {
        using var h = new WallTestHarness();
        var scenario = await GradeVoteScenario.SeedAsync(h, grade: "6A");
        var climber = await scenario.ClimberAsync("climber");
        await scenario.VoteAsync(climber, "6A+");
        scenario.Setter.PreferFontGrades = false;

        var entry = (await AttentionKit.As(h, scenario.Setter).ListAsync()).Entries.Single(e => e.Kind == AttentionKind.DisputedGrade);

        Assert.NotEqual(entry.Grade!.SetLabel, entry.Grade.MoveLabel);
    }

    // The wall is a gym's section, and a climber's vote is open against its boulder's grade.
    internal static async Task<(GradeVoteScenario Scenario, User Admin)> SectionDisputeAsync(WallTestHarness h, string state)
    {
        var scenario = await GradeVoteScenario.SeedAsync(h);
        var climber = await scenario.ClimberAsync("climber");
        await scenario.VoteAsync(climber, "6B");
        var admin = await GymKit.AccountAsync(h, "gymadmin");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (admin, GymRole.Admin));
        await using var db = h.CreateContext();
        var wall = (await db.Walls.FindAsync(h.WallId))!;
        (wall.GymId, wall.Kind, wall.UnderMaintenance, wall.IsActive) = (gymId, WallKind.Section, true, state != "closed section");
        var boulder = (await db.Boulders.FindAsync(scenario.BoulderId))!;
        boulder.IsArchived = state == "archived";
        boulder.TakenDown = state == "taken down" ? BoulderTakeDown.ByGym : null;
        await db.SaveChangesAsync();
        return (scenario, admin);
    }
}
