// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>A dispute that lapsed and opens again on the same grade shows its earlier rounds; a decision ends the chain.</summary>
public sealed class GradeDiscussionEarlierRoundTests
{
    [Fact]
    public async Task TwoLapsesInARow_BothShowAboveTheNewRound()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var anna = await s.ClimberAsync("anna");
        await s.VoteAsync(anna, "6B");
        await Post(s, anna, "One.");
        await s.As(anna).WithdrawAsync(s.BoulderId, 1);
        await s.VoteAsync(anna, "6B");
        await Post(s, anna, "Two.");
        await s.As(anna).WithdrawAsync(s.BoulderId, 1);

        await s.VoteAsync(anna, "6B");
        await Post(s, anna, "Three.");

        var thread = (await Thread(s, anna))!;
        Assert.Equal([("One.", true), ("Two.", true), ("Three.", false)], thread.Messages.Select(m => (m.Text, m.IsEarlier)));
        Assert.Equal(3, thread.MessageCount);
    }

    [Fact]
    public async Task ADecisionThatKeepsTheGrade_EndsTheChain_AndItsRoundKeepsTheLapsesBeforeIt()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var anna = await s.ClimberAsync("anna");
        await s.VoteAsync(anna, "6B");
        await Post(s, anna, "Lapsed.");
        await s.As(anna).WithdrawAsync(s.BoulderId, 1);
        await s.VoteAsync(anna, "6B");
        await Post(s, anna, "Decided.");
        await s.As(s.Setter).DecideAsync(s.BoulderId, new GradeDecision(null));

        // The settled round still shows what came before it, in the history.
        var history = (await Thread(s, anna, includeClosed: true))!;
        Assert.Equal([("Lapsed.", true), ("Decided.", false)], history.Messages.Select(m => (m.Text, m.IsEarlier)));

        // A new dispute does not take the decided round with it, nor what lies behind it.
        await s.VoteAsync(anna, "6B");
        var next = (await Thread(s, anna))!;
        Assert.True(next.IsOpen);
        Assert.Empty(next.Messages);
    }

    [Fact]
    public async Task ALapseBeforeAChangedGrade_IsNotShownInTheNextDispute()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var anna = await s.ClimberAsync("anna");
        await s.VoteAsync(anna, "6B");
        await Post(s, anna, "Lapsed.");
        await s.As(anna).WithdrawAsync(s.BoulderId, 1);
        await s.VoteAsync(anna, "6B");
        await s.As(s.Setter).DecideAsync(s.BoulderId, new GradeDecision("6B"));

        await s.VoteAsync(anna, "6C");

        Assert.Empty((await Thread(s, anna))!.Messages);
    }

    [Fact]
    public async Task AMessageOfABlockedAuthor_IsLeftOutOfTheEarlierRoundToo()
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

        await s.As(anna).WithdrawAsync(s.BoulderId, 1);
        await s.As(ben).WithdrawAsync(s.BoulderId, 1);
        await s.VoteAsync(anna, "6B");
        await s.VoteAsync(ben, "6B");

        Assert.Empty((await Thread(s, ben))!.Messages);
        Assert.Equal([("Hello.", true)], (await Thread(s, anna))!.Messages.Select(m => (m.Text, m.IsEarlier)));
    }

    private static Task<GradeDisputeThread?> Thread(GradeVoteScenario s, User reader, bool includeClosed = false) =>
        s.Discussions(reader).GetAsync(s.BoulderId, 1, includeClosed);

    private static Task<GradeDisputeThreadMessage> Post(GradeVoteScenario s, User writer, string text) =>
        s.Discussions(writer).PostAsync(s.BoulderId, 1, text);
}
