// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>Who learns that a grade is disputed: members and no one else.</summary>
public sealed class GradeDisputeReaderTests
{
    [Fact]
    public async Task AMember_ReadsTheDisputes_WithWhatTheyCountAs()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A", ["6B"]);
        var climber = await s.ClimberAsync("climber");
        await s.VoteAsync(climber, "6B");

        var found = Assert.Single(await ReadAsync(s, climber));

        Assert.Equal((s.BoulderId, 1, "6A", "6A+"), (found.BoulderId, found.Lap, found.SetGrade, found.CountsAs));
        Assert.Equal("6A+", (await s.BlockAsync(climber)).Average?.Label);
    }

    [Theory]
    [InlineData(WallRole.Guest)]
    [InlineData(null)]
    public async Task AGuestAndAStranger_GetTheSameAnswer_WithAndWithoutVotes(WallRole? role)
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var climber = await s.ClimberAsync("climber");
        var viewer = role is { } r ? await h.AddMemberAsync("viewer", r) : await GymKit.AccountAsync(h, "viewer");
        var before = await AnswerAsync(s, viewer);

        await s.VoteAsync(climber, "7A");

        Assert.Single(await ReadAsync(s, climber));
        Assert.Empty(await ReadAsync(s, viewer));
        Assert.Equal(before, await AnswerAsync(s, viewer));
        Assert.All(await s.As(viewer).GetAsync(s.BoulderId), b => Assert.Null(b.Average));
    }

    [Fact]
    public async Task TheAppsAnswer_NamesOnlyTheDisputes_AndTheVotesAnswerGetsNoNewField()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var climber = await s.ClimberAsync("climber");
        await s.VoteAsync(climber, "6A+");

        Assert.Equal(
            $"{{\"disputes\":[{{\"boulderId\":\"{s.BoulderId}\",\"lap\":1,\"grade\":null}}]}}",
            await AnswerAsync(s, climber));
        Assert.DoesNotContain("average", JsonSerializer.Serialize(await s.As(climber).GetAsync(s.BoulderId), JsonSerializerOptions.Web), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(DraftViewer.KioskActAsMember, true)]
    [InlineData(DraftViewer.KioskAnonymous, false)]
    public async Task ATablet_HasTheMarkOnlyWhereItHasTheVoteCard(DraftViewer viewer, bool shown)
    {
        using var h = new WallTestHarness();
        var s = await DisputedAsync(h);

        var card = (await s.GradeVotes(viewer).GetAsync(s.LiveId)).Any(b => b.CanVote || b.Leading is not null);
        var marked = (await s.Disputes(viewer).ForWallAsync(h.WallId)).Count > 0;

        Assert.Equal((shown, shown), (card, marked));
    }

    [Theory]
    [InlineData(DraftViewer.KioskAnonymous)]
    [InlineData(DraftViewer.Visitor)]
    [InlineData(DraftViewer.ShareAnonymous)]
    [InlineData(DraftViewer.ShareNonMember)]
    public async Task TabletsVisitorsAndShareLinks_LearnNothing(DraftViewer viewer)
    {
        using var h = new WallTestHarness();
        var s = await DisputedAsync(h);

        Assert.Single(await s.Disputes(DraftViewer.Member).ForWallAsync(h.WallId));
        Assert.Empty(await s.Disputes(viewer).ForWallAsync(h.WallId));
    }

    private static async Task<DraftExposureScenario> DisputedAsync(WallTestHarness h)
    {
        var s = await DraftExposureScenario.SeedAsync(h);
        await using (var db = h.CreateContext())
        {
            (await db.Boulders.SingleAsync(b => b.Id == s.LiveId)).Grade = "6A";
            await db.SaveChangesAsync();
        }

        await KioskBylineChecks.VoteOnLiveAsync(h, s);
        return s;
    }

    private static async Task<IReadOnlyList<GradeDispute>> ReadAsync(GradeVoteScenario s, Entities.User user)
    {
        s.Harness.ActingUser = user;
        return await new GradeDisputeReader(s.Harness.DbContextFactory, s.Harness.CurrentUser).ForWallAsync(s.Harness.WallId);
    }

    // The app's answer as sent: the status alone for a refusal.
    private static async Task<string> AnswerAsync(GradeVoteScenario s, Entities.User user)
    {
        s.Harness.ActingUser = user;
        var h = s.Harness;
        var reader = new GradeDisputeReader(h.DbContextFactory, h.CurrentUser);
        var controller = new DeviceGradeDisputesController(h.DbContextFactory, h.CurrentUser, reader)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };
        return await controller.Get(h.WallId, default) switch
        {
            OkObjectResult ok => JsonSerializer.Serialize(ok.Value, JsonSerializerOptions.Web),
            var other => other.GetType().Name,
        };
    }
}
