// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Hidden;

/// <summary>What others see of a hidden account (nothing, in no number) and what it sees itself (everything of its own).</summary>
public sealed class HiddenAccountTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Others_SeeNoTraceInListsAndNumbers(bool asAdmin)
    {
        using var h = new WallTestHarness();
        var s = await HiddenScenario.SeedAsync(h);
        h.ActingUser = asAdmin ? s.Admin : s.Member;

        Assert.DoesNotContain(await h.WallService.GetMembersAsync(h.WallId), m => m.UserId == s.Tester.Id);
        Assert.DoesNotContain(await HiddenScenario.Progression(h).GetWallLeaderboardAsync(h.WallId), e => e.UserId == s.Tester.Id);
        Assert.Equal(3, (await h.WallService.GetMyWallsAsync()).Single().Members.Count);
        Assert.False(await h.WallService.UsersShareAWallAsync(h.ActingUser.Id, s.Tester.Id));
        Assert.Empty(await h.WallService.GetBoulderSetterNamesAsync(h.WallId));
        var rating = await HiddenScenario.Feedback(h).GetRatingAsync(s.BoulderId);
        Assert.Equal(5, rating.Average);
        Assert.Equal(1, rating.Count);
        Assert.Null(await h.BoulderService.GetActiveProposalAsync(s.BoulderId));

        await using var db = h.CreateContext();
        db.CurrentUserId = h.ActingUser.Id;
        Assert.DoesNotContain(await db.Attempts.ToListAsync(), a => a.UserId == s.Tester.Id);
        Assert.Empty(await db.BoulderComments.ToListAsync());
        Assert.Empty(await db.ActivityLog.ToListAsync());
        Assert.Empty(await db.ClimbingSessions.ToListAsync());
    }

    [Fact]
    public async Task TheHiddenAccountsBoulder_Stays_CreditedToNobody()
    {
        using var h = new WallTestHarness();
        var s = await HiddenScenario.SeedAsync(h);
        h.ActingUser = s.Member;

        var row = (await HiddenScenario.Feedback(h).GetBoulderListAsync(h.WallId)).Single(i => i.Boulder.Id == s.TesterBoulderId);

        Assert.Equal(PlaceholderIdentity.DisplayName, row.AuthorDisplay);
    }

    [Fact]
    public async Task TheHiddenAccount_SeesItsOwnData()
    {
        using var h = new WallTestHarness();
        var s = await HiddenScenario.SeedAsync(h);
        h.ActingUser = s.Tester;

        Assert.Contains(await h.WallService.GetMembersAsync(h.WallId), m => m.UserId == s.Tester.Id);
        Assert.Contains(await HiddenScenario.Progression(h).GetWallLeaderboardAsync(h.WallId), e => e.UserId == s.Tester.Id);
        Assert.Equal(1, (await HiddenScenario.Feedback(h).GetRatingAsync(s.BoulderId)).MyRating);
        Assert.Single(await h.AttemptService.GetMyAttemptsAsync());
        var row = (await HiddenScenario.Feedback(h).GetBoulderListAsync(h.WallId)).Single(i => i.Boulder.Id == s.TesterBoulderId);
        Assert.Equal("tester@test", row.AuthorDisplay);
    }

    [Fact]
    public async Task AContextWithNoViewer_AsSharedDocumentsAreBuilt_HidesTheAccount()
    {
        using var h = new WallTestHarness();
        await HiddenScenario.SeedAsync(h);

        await using var db = h.RootContextFactory.CreateDbContext();

        Assert.Empty(await db.BoulderComments.ToListAsync());
        Assert.Empty(await db.BetaVideos.ToListAsync());
        Assert.Single(await db.Attempts.ToListAsync());
        await using var everything = h.RootContextFactory.CreateUnfilteredDbContext();
        Assert.Equal(2, await everything.Attempts.CountAsync());
    }

    [Fact]
    public async Task OnlyAWallAdmin_SeesItInTheMembersAdmin_Marked_AndCanRemoveIt()
    {
        using var h = new WallTestHarness();
        var s = await HiddenScenario.SeedAsync(h);

        h.ActingUser = s.Member;
        Assert.DoesNotContain(await h.WallService.GetMemberListAsync(h.WallId), m => m.UserId == s.Tester.Id);
        h.ActingUser = s.Admin;
        var listed = await h.WallService.GetMemberListAsync(h.WallId);
        Assert.True(listed.Single(m => m.UserId == s.Tester.Id).IsHidden);
        Assert.All(listed.Where(m => m.UserId != s.Tester.Id), m => Assert.False(m.IsHidden));

        await WallMembershipServiceTests.Service(h).RemoveMemberAsync(h.WallId, s.Tester.Id);

        await using var db = h.CreateContext();
        Assert.False(await db.WallMembers.AnyAsync(m => m.UserId == s.Tester.Id));
        Assert.NotNull((await db.ClimbingSessions.IgnoreQueryFilters().SingleAsync(c => c.UserId == s.Tester.Id)).EndedAt);
    }

    [Fact]
    public async Task ItsOpenGradeProposal_BlocksNobody_AndItReplacesNobodys()
    {
        using var h = new WallTestHarness();
        var s = await HiddenScenario.SeedAsync(h);

        h.ActingUser = s.Member;
        await h.BoulderService.ProposeGradeAsync(s.BoulderId, "6C");
        Assert.Equal("6C", (await h.BoulderService.GetActiveProposalAsync(s.BoulderId))?.ProposedGrade);

        h.ActingUser = s.Tester;
        await Assert.ThrowsAsync<UserFacingException>(() => h.BoulderService.ProposeGradeAsync(s.BoulderId, "8A"));
    }

    [Fact]
    public async Task TheKiosk_OffersNoHiddenAccount()
    {
        using var h = new WallTestHarness();
        var s = await HiddenScenario.SeedAsync(h);
        await using (var db = h.CreateContext())
        {
            foreach (var row in await db.WallMembers.Where(m => m.UserId == s.Tester.Id || m.UserId == s.Member.Id).ToListAsync())
            {
                row.KioskConsentedAt = DateTimeOffset.UtcNow;
            }

            await db.SaveChangesAsync();
        }

        Assert.Equal([s.Member.Id], (await h.KioskService.GetConsentingUsersAsync(h.WallId)).Select(u => u.UserId));
        Assert.False(await h.KioskService.VerifyPinAsync(h.WallId, s.Tester.Id, null));
    }
}
