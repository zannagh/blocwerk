// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Moderation;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>
/// The word filter: whole words, ignoring case, refused rather than rewritten, on the free text people write.
/// </summary>
public sealed class ProhibitedWordListTests
{
    private const string Refused = "what a slut move";

    [Theory]
    [InlineData("Nice crimp, the dicke Leiste is a jug!")]
    [InlineData("Spicy heel hook in Scunthorpe")]
    [InlineData("Crimp porn: jam the chink, then a fag at the car")]
    [InlineData("Route von Adolf Fick, Hütten huren")]
    [InlineData("")]
    [InlineData(null)]
    public void ClimbingText_AndWordsThatOnlyContainARefusedOne_AreAllowed(string? text) =>
        Assert.True(ProhibitedWordList.Current.Allows(text));

    [Theory]
    [InlineData("You WHORE!")]
    [InlineData("so,ein.Wichser")]
    [InlineData("hurensöhne alle")]
    [InlineData("ｗｈｏｒｅ")]
    [InlineData("wh\u200Bore")]
    [InlineData("wh\u00ADore and more")]
    [InlineData("nig\u034Fger")]
    [InlineData("wh\uFE0Fo\u034Fre")]
    [InlineData("\U0001D430\U0001D421\U0001D428\U0001D42B\U0001D41E")]
    public void ARefusedWord_IsFoundAsAWholeWord_IgnoringCaseAndPunctuation(string text) =>
        Assert.False(ProhibitedWordList.Current.Allows(text));

    [Fact]
    public void TheOperatorsWords_JoinTheBuiltInOnes()
    {
        var list = new ProhibitedWordList(" Choss , sandbagger");

        Assert.Equal(new ProhibitedWordList(null).Count + 2, list.Count);
        Assert.False(list.Allows("pure CHOSS up there"));
        Assert.False(list.Allows(Refused));
        Assert.True(ProhibitedWordList.Current.Allows("pure choss up there"));
    }

    [Fact]
    public void TheOperatorsEntries_ThatAreNoSingleWord_AreNamedAsUnmatchable()
    {
        var list = new ProhibitedWordList("choss, bad beta, sand-bagger,ｃｈｏｓｓｙ");

        Assert.Equal(["bad beta", "sand-bagger"], list.Unmatchable);
        Assert.False(list.Allows("so chossy"));
        Assert.Empty(new ProhibitedWordList(null).Unmatchable);
    }

    [Fact]
    public async Task AComment_WithARefusedWord_IsRefused_AndNotStored()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        h.ActingUser = s.Member;

        var refused = await Assert.ThrowsAsync<UserFacingException>(() =>
            ModerationScenario.Comments(h).AddCommentAsync(s.BoulderId, Refused));

        Assert.Equal(ProhibitedWordList.Message, refused.Message);
        await using var db = h.CreateContext();
        Assert.False(await db.BoulderComments.AnyAsync(c => c.Text == Refused));
    }

    [Fact]
    public async Task WallBoulderAndHoldTypeNames_WithARefusedWord_AreRefused()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        await h.BoulderService.CreateBoulderAsync(h.WallId, "Fine", null, [new BoulderHoldInput(holds[0].Id)]);

        await Assert.ThrowsAsync<UserFacingException>(() => h.WallService.UpdateWallAsync(h.WallId, "Wall", Refused));
        await Assert.ThrowsAsync<UserFacingException>(() =>
            h.BoulderService.CreateBoulderAsync(h.WallId, Refused, null, [new BoulderHoldInput(holds[0].Id)]));
        await Assert.ThrowsAsync<UserFacingException>(() => h.WallHoldTypes.AddAsync(h.WallId, Refused));
        Assert.Throws<UserFacingException>(() => BoulderCustomRule.Normalize(Refused));

        await using var db = h.CreateContext();
        Assert.Equal(["Fine"], await db.Boulders.Where(b => b.WallId == h.WallId).Select(b => b.Name).ToListAsync());
        Assert.NotEqual(Refused, (await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == h.WallId)).Description);
    }
}
