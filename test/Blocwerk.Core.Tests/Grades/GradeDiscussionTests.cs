// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>The discussion about a disputed grade: when it opens, who writes in it, and when it leaves the view.</summary>
public sealed class GradeDiscussionTests
{
    [Fact]
    public async Task ADisagreeingVote_OpensTheDiscussion_ForThoseWhoVoted()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var (anna, ben) = (await s.ClimberAsync("anna"), await s.ClimberAsync("ben"));
        Assert.Null(await Thread(s, anna));

        await s.VoteAsync(anna, "6B");
        var open = await Thread(s, anna);

        Assert.True(open!.IsOpen);
        Assert.Equal(("6A", 0, true), (open.SetGrade, open.MessageCount, open.CanPost));

        // Ben has not said what he thinks, so he reads along but does not write.
        var reading = await Thread(s, ben);
        Assert.Equal((true, false), (reading!.IsOpen, reading.CanPost));
        await Assert.ThrowsAsync<UserFacingException>(() => Post(s, ben, "me too"));
    }

    [Fact]
    public async Task VotersAndSetters_Write_InOrder_AndTheSetterIsMarked()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var (anna, ben) = (await s.ClimberAsync("anna"), await s.ClimberAsync("ben"));
        await s.VoteAsync(anna, "6B");
        await s.VoteAsync(ben, "6A"); // felt right: has a say too

        await Post(s, anna, "The sloper felt a grade harder.");
        await Post(s, s.Setter, "It was wet. Try the heel hook.");
        await Post(s, ben, "I agree with the setter.");

        var thread = (await Thread(s, ben))!;
        Assert.Equal(["The sloper felt a grade harder.", "It was wet. Try the heel hook.", "I agree with the setter."], thread.Messages.Select(m => m.Text));
        Assert.Equal([false, true, false], thread.Messages.Select(m => m.IsDecider));
        Assert.Equal(3, thread.MessageCount);
    }

    [Fact]
    public async Task WhenTheSettersDecide_TheDiscussionLeavesTheView_AndAMessageIsRefused()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var anna = await s.ClimberAsync("anna");
        await s.VoteAsync(anna, "6B");
        await Post(s, anna, "Harder.");

        await s.As(s.Setter).DecideAsync(s.BoulderId, new GradeDecision("6B"));

        var closed = (await Thread(s, anna))!;
        Assert.Equal((false, false, "6B", 1), (closed.IsOpen, closed.CanPost, closed.ResolvedGrade, closed.MessageCount));
        Assert.Empty(closed.Messages);
        Assert.Equal(GradeDisputeThreadService.NotOpenMessage, (await Assert.ThrowsAsync<UserFacingException>(() => Post(s, anna, "Late."))).Message);

        // The history is there for whoever asks for it.
        Assert.Equal(["Harder."], (await Thread(s, anna, includeClosed: true))!.Messages.Select(m => m.Text));
    }

    [Fact]
    public async Task ANewDispute_AfterAnotherGradeWasSet_StartsAnEmptyDiscussion_ThePastOneStaysAsHistory()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var anna = await s.ClimberAsync("anna");
        await s.VoteAsync(anna, "6B");
        await Post(s, anna, "First round.");
        await s.As(s.Setter).DecideAsync(s.BoulderId, new GradeDecision("6B"));

        await s.VoteAsync(anna, "6C");
        var second = (await Thread(s, anna))!;

        Assert.Equal((true, 0), (second.IsOpen, second.MessageCount));
        await Post(s, anna, "Second round.");
        Assert.Equal(["Second round."], (await Thread(s, anna))!.Messages.Select(m => m.Text));
        await using var db = h.CreateContext();
        Assert.Equal(2, await db.GradeDiscussions.CountAsync());
        Assert.Equal(1, await db.GradeDiscussions.CountAsync(d => d.ResolvedAt == null));
    }

    [Fact]
    public async Task ADisputeThatLapsedAndOpensAgainOnTheSameGrade_ShowsTheEarlierRoundAboveTheNewOne()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var anna = await s.ClimberAsync("anna");
        await s.VoteAsync(anna, "6B");
        await Post(s, anna, "First round.");
        await s.As(anna).WithdrawAsync(s.BoulderId, 1);
        Assert.False((await Thread(s, anna))!.IsOpen);

        await s.VoteAsync(anna, "6B");
        var again = (await Thread(s, anna))!;

        Assert.True(again.IsOpen);
        Assert.Equal(1, again.MessageCount);
        var earlier = Assert.Single(again.Messages);
        Assert.Equal(("First round.", true), (earlier.Text, earlier.IsEarlier));

        await Post(s, anna, "Second round.");
        var both = (await Thread(s, anna))!.Messages;
        Assert.Equal([("First round.", true), ("Second round.", false)], both.Select(m => (m.Text, m.IsEarlier)));
        await using var db = h.CreateContext();
        Assert.Equal(2, await db.GradeDiscussions.CountAsync());
    }

    [Fact]
    public async Task TakingBackTheLastDisagreeingVote_ClosesTheDiscussion()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var (anna, ben) = (await s.ClimberAsync("anna"), await s.ClimberAsync("ben"));
        await s.VoteAsync(anna, "6B");
        await s.VoteAsync(ben, "6B");

        await s.As(anna).WithdrawAsync(s.BoulderId, 1);
        Assert.True((await Thread(s, ben))!.IsOpen);

        await s.As(ben).WithdrawAsync(s.BoulderId, 1);
        Assert.False((await Thread(s, ben))!.IsOpen);

        // Changing the grade in the form closes a round as well.
        await s.VoteAsync(anna, "6B");
        Assert.True((await Thread(s, anna))!.IsOpen);
        h.ActingUser = s.Setter;
        await h.BoulderService.ReviseBoulderAsync(s.BoulderId, null, grade: "6A+");
        Assert.Equal(("6A+", false), ((await Thread(s, anna))!.ResolvedGrade, (await Thread(s, anna))!.IsOpen));
    }

    [Fact]
    public async Task ADisputeFromBeforeDiscussions_HasAnOpenThread_TheFirstMessageOpens()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var anna = await s.ClimberAsync("anna");
        await s.VoteAsync(anna, "6B");
        await using (var db = h.CreateContext())
        {
            await db.GradeDiscussions.ExecuteDeleteAsync();
        }

        Assert.Equal((true, 0), ((await Thread(s, anna))!.IsOpen, (await Thread(s, anna))!.MessageCount));
        await Post(s, anna, "Still harder.");

        Assert.Equal(1, (await Thread(s, anna))!.MessageCount);
    }

    [Fact]
    public async Task AMessage_NeedsText_OfARightLength_AndReplaysOnce()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var anna = await s.ClimberAsync("anna");
        await s.VoteAsync(anna, "6B");

        await Assert.ThrowsAsync<UserFacingException>(() => Post(s, anna, "   "));
        await Assert.ThrowsAsync<UserFacingException>(() => Post(s, anna, new string('x', GradeDiscussionMessage.MaxLength + 1)));

        var key = Guid.NewGuid();
        var first = await s.Discussions(anna).PostAsync(s.BoulderId, 1, "Once.", key);
        var again = await s.Discussions(anna).PostAsync(s.BoulderId, 1, "Once.", key);
        Assert.Equal(first.Id, again.Id);
        Assert.Equal(1, (await Thread(s, anna))!.MessageCount);
    }

    [Fact]
    public async Task AMessage_IsRemovedByItsAuthor_AndByTheWallsAdmin_NotByAnotherClimber()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var (anna, ben) = (await s.ClimberAsync("anna"), await s.ClimberAsync("ben"));
        await s.VoteAsync(anna, "6B");
        await s.VoteAsync(ben, "6B");
        var first = await Post(s, anna, "One.");
        var second = await Post(s, anna, "Two.");

        var asBen = (await Thread(s, ben))!.Messages;
        Assert.Equal([false, false], asBen.Select(m => m.CanDelete));
        await Assert.ThrowsAsync<InvalidOperationException>(() => s.Discussions(ben).DeleteAsync(first.Id));

        await s.Discussions(anna).DeleteAsync(first.Id);
        Assert.Equal([true], (await Thread(s, h.Owner))!.Messages.Select(m => m.CanDelete));
        await s.Discussions(h.Owner).DeleteAsync(second.Id);
        Assert.Equal(0, (await Thread(s, anna))!.MessageCount);
    }

    [Fact]
    public async Task ABlockedAuthor_IsLeftOutOfTheBlockersView()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var (anna, ben) = (await s.ClimberAsync("anna"), await s.ClimberAsync("ben"));
        await s.VoteAsync(anna, "6B");
        await s.VoteAsync(ben, "6B");
        await Post(s, anna, "Hello.");
        await using (var db = h.CreateContext())
        {
            db.UserBlocks.Add(new UserBlock { BlockerId = ben.Id, BlockedId = anna.Id });
            await db.SaveChangesAsync();
        }

        Assert.Empty((await Thread(s, ben))!.Messages);
        Assert.Single((await Thread(s, anna))!.Messages);
    }

    private static Task<GradeDisputeThread?> Thread(GradeVoteScenario s, User reader, bool includeClosed = false) =>
        s.Discussions(reader).GetAsync(s.BoulderId, 1, includeClosed);

    private static Task<GradeDisputeThreadMessage> Post(GradeVoteScenario s, User writer, string text) =>
        s.Discussions(writer).PostAsync(s.BoulderId, 1, text);
}
