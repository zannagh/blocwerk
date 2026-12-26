// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using static Blocwerk.Core.Tests.Gyms.StyleKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Who may say what a gym's boulder is like.</summary>
public sealed class SectionStyleVoteTests
{
    [Fact]
    public async Task Voting_NeedsALog_ATryIsEnough_AndSendingLessTakesBack()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        var styles = StylesAs(h, climber);
        Assert.False((await ReadAsync(h, w, climber)).MaySayStyles);
        await RefusedAsync(SectionStyleService.NeedsLogMessage, () => styles.VoteAsync(w.BoulderId, BoulderStyle.Power, BoulderHoldType.None));

        await LogAsync(h, w.BoulderId, climber);
        await styles.VoteAsync(w.BoulderId, BoulderStyle.Power | BoulderStyle.Dynamic, BoulderHoldType.Crimp);
        await styles.VoteAsync(w.BoulderId, BoulderStyle.Power, BoulderHoldType.None);

        var seen = await ReadAsync(h, w, climber);
        Assert.True(seen.MaySayStyles);
        Assert.Equal(new SectionStyleChoice(BoulderStyle.Power, BoulderHoldType.None), seen.MyStyles);
        Assert.Null(seen.HiddenStyles);
        await styles.VoteAsync(w.BoulderId, BoulderStyle.None, BoulderHoldType.None);
        Assert.Empty(await RowsAsync(h));
    }

    [Fact]
    public async Task WhoeverAddedIt_VotesWithoutALog()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);

        await StylesAs(h, w.Moderator).VoteAsync(w.BoulderId, BoulderStyle.Funky, BoulderHoldType.None);

        Assert.Equal("Funky:1 | ", Voted((await ReadAsync(h, w, w.Owner)).Boulder.Tags!));
    }

    [Fact]
    public async Task ThreeAtMost_BuiltInOnes_OnABoulderThatStandsThere()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var styles = StylesAs(h, w.Moderator);
        var three = BoulderStyle.Power | BoulderStyle.Dynamic;

        await RefusedAsync(SectionStyleService.TooManyMessage, () => styles.VoteAsync(w.BoulderId, three, BoulderHoldType.Jug | BoulderHoldType.Crimp));
        await RefusedAsync(SectionStyleChoice.UnknownMessage, () => styles.VoteAsync(w.BoulderId, (BoulderStyle)(1 << 16), BoulderHoldType.None));
        await RefusedAsync(SectionStyleChoice.UnknownMessage, () => styles.VoteAsync(w.BoulderId, BoulderStyle.None, (BoulderHoldType)128));
        await styles.VoteAsync(w.BoulderId, three, BoulderHoldType.Jug);

        await SectionBoulderServiceTests.BouldersAs(h, w.Moderator).ArchiveAsync(w.BoulderId);
        Assert.False((await ReadAsync(h, w, w.Moderator)).MaySayStyles);
        await RefusedAsync(SectionStyleService.GoneMessage, () => styles.VoteAsync(w.BoulderId, BoulderStyle.Power, BoulderHoldType.None));
        Assert.Single(await RowsAsync(h));

        // One's own word can be taken back at any time.
        await styles.VoteAsync(w.BoulderId, BoulderStyle.None, BoulderHoldType.None);
        Assert.Empty(await RowsAsync(h));
    }

    [Fact]
    public async Task NeverFromAKiosk_NorWithoutTheRules()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        await Assert.ThrowsAsync<KioskRestrictedException>(
            () => StylesAs(h, w.Moderator, kiosk).VoteAsync(w.BoulderId, BoulderStyle.Power, BoulderHoldType.None));

        var newcomer = await GymKit.AccountAsync(h, "newcomer");
        newcomer.TermsAcceptedAt = null;
        await Assert.ThrowsAsync<TermsNotAcceptedException>(
            () => StylesAs(h, newcomer).VoteAsync(w.BoulderId, BoulderStyle.Power, BoulderHoldType.None));
    }

    [Fact]
    public async Task OnlyTheGymsPeople_Hide_AndWhatIsHiddenIsNotListed()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await VoterAsync(h, w, "climber", BoulderStyle.Power | BoulderStyle.Funky, BoulderHoldType.Sloper);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => StylesAs(h, climber).HideAsync(w.BoulderId, BoulderStyle.Power, BoulderHoldType.None));

        await StylesAs(h, w.Moderator).HideAsync(w.BoulderId, BoulderStyle.Power, BoulderHoldType.Sloper);

        var seen = await ReadAsync(h, w, w.Moderator);
        Assert.Equal("Funky:1 | ", Voted(seen.Boulder.Tags!));
        Assert.Equal(new SectionStyleChoice(BoulderStyle.Power, BoulderHoldType.Sloper), seen.HiddenStyles);
    }

    [Fact]
    public async Task TheGymsWord_ReplacesVotes_AnOlderClientKeepsIt_AndAClimberMayNotSendIt()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await VoterAsync(h, w, "climber", BoulderStyle.Power | BoulderStyle.Funky, BoulderHoldType.Crimp);
        var gym = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);

        var named = await gym.EditAsync(w.BoulderId, new("6A", "red", Styles: BoulderStyle.Power, HoldTypes: BoulderHoldType.Crimp));
        var renamed = await gym.EditAsync(w.BoulderId, new(null, "red", "Roof"));

        Assert.Equal((BoulderStyle.Power, BoulderHoldType.Crimp), (renamed.Tags!.Styles, renamed.Tags.HoldTypes));
        Assert.Equal("Funky:1 | ", Voted(named.Tags!));
        await RefusedAsync(SectionStyleChoice.UnknownMessage, () => gym.EditAsync(w.BoulderId, new(null, "red", Styles: (BoulderStyle)(1 << 20))));

        var climber = await GymKit.AccountAsync(h, "adder");
        await using (var db = h.CreateContext())
        {
            await db.Gyms.ExecuteUpdateAsync(s => s.SetProperty(g => g.ClimbersAddBoulders, true));
        }

        var theirs = SectionBoulderServiceTests.BouldersAs(h, climber);
        await RefusedAsync(
            SectionBoulderService.TagsAreTheGymsMessage, () => theirs.AddAsync(w.SectionId, new("6A", "blue", Styles: BoulderStyle.Power)));
        var added = await theirs.AddAsync(w.SectionId, new("6A", "blue", Styles: BoulderStyle.None));
        await RefusedAsync(
            SectionBoulderService.TagsAreTheGymsMessage, () => theirs.EditAsync(added.Id, new(null, "blue", HoldTypes: BoulderHoldType.Jug)));
    }

    private static async Task RefusedAsync(string message, Func<Task> act) =>
        Assert.Equal(message, (await Assert.ThrowsAsync<UserFacingException>(act)).Message);
}
