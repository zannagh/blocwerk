// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>Who may write in a grade discussion, who is told of a message, and when a dispute that ended takes its talk with it.</summary>
public sealed class GradeDiscussionRightsTests
{
    [Fact]
    public async Task AVoterOfAnOldRound_CannotWriteInTheNextOne_UntilTheyVoteAgain()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var (anna, ben) = (await s.ClimberAsync("anna"), await s.ClimberAsync("ben"));
        await s.VoteAsync(anna, "6B");
        await s.As(s.Setter).DecideAsync(s.BoulderId, new GradeDecision(null));
        await s.VoteAsync(ben, "6B"); // a new round: only ben is in it

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => s.Discussions(anna).PostAsync(s.BoulderId, 1, "Back again."));
        Assert.Equal(GradeDisputeThreadService.NotParticipantMessage, refused.Message);

        await s.VoteAsync(anna, "6B");
        await s.Discussions(anna).PostAsync(s.BoulderId, 1, "Back again.");
    }

    [Fact]
    public async Task APushAboutAMessage_GoesToDecidersAndOpenVoters_NotToOldVotersNorBlockers()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var old = await s.ClimberAsync("old");
        await s.VoteAsync(old, "6B");
        await s.As(s.Setter).DecideAsync(s.BoulderId, new GradeDecision(null)); // old's vote is settled
        var (anna, ben, cara, dan) = (await s.ClimberAsync("anna"), await s.ClimberAsync("ben"), await s.ClimberAsync("cara"), await s.ClimberAsync("dan"));
        await s.VoteAsync(anna, "6B");
        await s.VoteAsync(ben, "6B");
        await s.VoteAsync(cara, "6B");
        await using (var db = h.CreateContext())
        {
            db.UserBlocks.Add(new UserBlock { BlockerId = ben.Id, BlockedId = anna.Id });
            await db.SaveChangesAsync();
        }

        await using var read = h.CreateContext();
        var to = await PushNotificationService.GradeDiscussionRecipientsAsync(read, h.WallId, s.BoulderId, 1, anna.Id);

        Assert.Contains(s.Setter.Id, to);
        Assert.Contains(cara.Id, to);
        Assert.DoesNotContain(old.Id, to);
        Assert.DoesNotContain(ben.Id, to);
        Assert.DoesNotContain(dan.Id, to);
        Assert.DoesNotContain(anna.Id, to);
    }

    [Fact]
    public void AnAuthor_IsToldOnceInTheThrottleWindow_ThenAgain()
    {
        var clock = new FakeClock();
        var memory = new AscentNoticeMemory(clock, TimeSpan.FromMinutes(10));
        var (boulder, author) = (Guid.NewGuid(), Guid.NewGuid());

        Assert.True(memory.TryClaim(boulder, author));
        clock.Now += TimeSpan.FromMinutes(9);
        Assert.False(memory.TryClaim(boulder, author));
        clock.Now += TimeSpan.FromMinutes(2);
        Assert.True(memory.TryClaim(boulder, author));
    }

    [Fact]
    public async Task WhenTheDisputeEndsBySomethingElse_TheTalkLeaves_AndTheNextDisputeOnTheSameGradeShowsItAsTheEarlierRound()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var anna = await s.ClimberAsync("anna");
        await s.VoteAsync(anna, "6B");
        await s.Discussions(anna).PostAsync(s.BoulderId, 1, "Harder.");

        // Her log goes, and with it her vote's standing.
        Guid attemptId;
        await using (var db = h.CreateContext())
        {
            attemptId = (await db.Attempts.SingleAsync(a => a.UserId == anna.Id)).Id;
        }

        h.ActingUser = anna;
        await h.AttemptService.DeleteAttemptAsync(attemptId);
        Assert.False((await Thread(s, anna))?.IsOpen ?? false);

        await s.LogAsync(anna);
        await s.VoteAsync(anna, "6B");
        var second = (await Thread(s, anna))!;

        Assert.True(second.IsOpen);
        Assert.Equal([("Harder.", true)], second.Messages.Select(m => (m.Text, m.IsEarlier)));
        await using var check = h.CreateContext();
        Assert.Equal(1, await check.GradeDiscussions.CountAsync(d => d.ResolvedAt != null));
        Assert.Empty(await check.GradeDiscussionMessages.Where(m => m.Discussion.ResolvedAt == null).ToListAsync());
    }

    private static Task<GradeDisputeThread?> Thread(GradeVoteScenario s, User reader) => s.Discussions(reader).GetAsync(s.BoulderId, 1, false);

    private sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
