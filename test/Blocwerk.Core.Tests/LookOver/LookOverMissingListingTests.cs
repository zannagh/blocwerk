// <copyright file="LookOverMissingListingTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Enums;
using Blocwerk.Core.LookOver;
using Blocwerk.Core.ScanCarry;
using Blocwerk.Web.Components.Shared.LookOver;

namespace Blocwerk.Core.Tests.LookOver;

/// <summary>
/// The page's section "Holds the update could not find": such a hold is asked about there and is not a card, the
/// holds are asked in an order that puts boulders first and neighbours next to each other, and the words say what an
/// answer did.
/// </summary>
public class LookOverMissingListingTests
{
    private static readonly Guid Panel = Guid.NewGuid();
    private static readonly LookOverBoulder Crimp = new(Guid.NewGuid(), "Crimp line", true);
    private static readonly LookOverBoulder Warmup = new(Guid.NewGuid(), "Warm-up", false);

    [Fact]
    public void TheHolds_AreAskedBouldersFirst_ThenThoseUnderANewHold_ThenRowByRowAlongThePhoto()
    {
        var lowRight = Missing(0.9, 0.82);
        var topRight = Missing(0.8, 0.1);
        var topLeft = Missing(0.2, 0.12);
        var covered = Missing(0.5, 0.9) with { Covered = true, OtherHoldId = Guid.NewGuid() };
        var onOne = Missing(0.5, 0.5, Crimp);
        var onTwo = Missing(0.6, 0.95, Crimp, Warmup);
        var card = View(LookOverFindingKind.UnsureMatch, Crimp);
        var listing = new LookOverListing();

        listing.Take([lowRight, card, topRight, covered, onOne, topLeft, onTwo]);

        Assert.Equal([onTwo.Id, onOne.Id, covered.Id, topLeft.Id, topRight.Id, lowRight.Id], listing.Missing(null).Select(f => f.Id));
        Assert.Equal([card.Id], listing.Cards.Select(f => f.Id));
        Assert.Equal([onTwo.Id], listing.Missing(Warmup.Id).Select(f => f.Id));
        Assert.Equal([LookOverFindingKind.UnsureMatch], listing.Kinds(onBouldersOnly: false, boulderId: null));
    }

    [Fact]
    public void AScanQuestion_HasItsOwnChip_AndSaysWhatTheScanGuesses()
    {
        var scan = Missing(0.5, 0.5) with { Kind = LookOverFindingKind.ScanUnsure, OtherHoldId = Guid.NewGuid() };
        var lost = Missing(0.6, 0.5);
        var listing = new LookOverListing();

        listing.Take([scan, lost]);

        Assert.Equal([lost.Id], listing.Queue(LookOverFilter.Missing, null).Select(f => f.Id));
        Assert.Equal([scan.Id], listing.Queue(new LookOverFilter(Kind: LookOverFindingKind.ScanUnsure), null).Select(f => f.Id));
        Assert.Equal("Which hold is it?", LookOverCopy.QueueLabel(scan));
        Assert.Equal(LookOverCopy.ScanGuessQuestion, LookOverCopy.Question(scan, hasGuess: true));
        Assert.Equal(LookOverCopy.ScanNoGuessQuestion, LookOverCopy.Question(scan, hasGuess: false));
        Assert.Equal(LookOverCopy.MissingQuestion, LookOverCopy.Question(lost, hasGuess: false));
    }

    [Fact]
    public void AHoldFoundAgainAtItsSpot_IsOfferedPlainly_NotAsTheScansDoubt()
    {
        var found = Missing(0.5, 0.5) with
        {
            Kind = LookOverFindingKind.ScanUnsure, OtherHoldId = Guid.NewGuid(), DiscardReason = nameof(NewHoldDiscardReason.InsideCarriedHold),
        };

        Assert.Equal(LookOverCopy.FoundAgainQuestion, LookOverCopy.Question(found, hasGuess: true));
        Assert.DoesNotContain("not sure", LookOverCopy.FoundAgainQuestion);
        Assert.DoesNotContain("scan", LookOverCopy.FoundAgainQuestion, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(nameof(ScanReason.Colour), "colour")]
    [InlineData(nameof(ScanReason.Size), "size")]
    [InlineData(nameof(ScanReason.PhotosDisagree), "two photos")]
    [InlineData(nameof(ScanReason.SpotDiffers), "far from where")]
    [InlineData(nameof(ScanReason.PhotoUnsure), "not sure")]
    public void AScanCard_SaysWhichRuleAsked(string rule, string words)
    {
        var scan = Missing(0.5, 0.5) with { Kind = LookOverFindingKind.ScanUnsure, DiscardReason = rule };

        Assert.Contains(words, LookOverCopy.ScanRule(scan));
    }

    [Fact]
    public void NoRuleLine_OnAHoldFoundAgain_OnAnOlderScanCard_OrOnAnotherKind()
    {
        var scan = Missing(0.5, 0.5) with { Kind = LookOverFindingKind.ScanUnsure };

        Assert.Null(LookOverCopy.ScanRule(scan with { DiscardReason = nameof(NewHoldDiscardReason.InsideCarriedHold) }));
        Assert.Null(LookOverCopy.ScanRule(scan));
        Assert.Null(LookOverCopy.ScanRule(Missing(0.5, 0.5) with { DiscardReason = nameof(ScanReason.Colour) }));
    }

    [Fact]
    public void AnAnsweredHold_LeavesTheQueue_TheOthersKeepTheirOrder_AndItIsListedAsAnswered()
    {
        var (first, second, third) = (Missing(0.1, 0.1), Missing(0.5, 0.1), Missing(0.9, 0.1));
        var listing = new LookOverListing();
        listing.Take([first, second, third]);

        var confirmed = second with { Status = LookOverFindingStatus.Settled, Answer = LookOverAnswer.Settle, HoldKept = false, CanUndo = true };
        var closed = third with { Status = LookOverFindingStatus.Closed, ClosedReason = LookOverCloseReason.RemovedInEditor, HoldKept = false, HoldId = null };
        listing.Take([first, confirmed, closed]);

        Assert.Equal([first.Id], listing.Missing(null).Select(f => f.Id));
        Assert.Equal([third.Id, second.Id], listing.MissingAnswered(null).Select(f => f.Id));
        Assert.Empty(listing.Cards);

        // Undone: back where it was, not at the end.
        listing.Take([first, second, closed]);
        Assert.Equal([first.Id, second.Id], listing.Missing(null).Select(f => f.Id));
    }

    [Fact]
    public void AnOpenFindingAboutAHoldThatIsNoLongerSuchAHold_IsACard()
    {
        // Its photo was taken again: the row is history, the finding can only be acknowledged, as a card.
        var stale = Missing(0.5, 0.5) with { HoldKept = false, HoldId = null };
        var listing = new LookOverListing();

        listing.Take([stale]);

        Assert.Empty(listing.Missing(null));
        Assert.Equal([stale.Id], listing.Cards.Select(f => f.Id));
    }

    [Fact]
    public void TheWords_SayWhatWasDone_AndHowManyHoldsABulkRemovalTakes()
    {
        var finding = Missing(0.5, 0.5, Crimp);
        string Answered(LookOverAnswer answer) => LookOverCopy.AnsweredLabel(finding with { Status = LookOverFindingStatus.Settled, Answer = answer });

        Assert.Equal("Is a hold on the new photo", Answered(LookOverAnswer.Reassign));
        Assert.Equal("Moved to where it is", Answered(LookOverAnswer.Moved));
        Assert.Equal("Still here", Answered(LookOverAnswer.Settle));
        Assert.Equal(
            "Hold merged in the duplicate review",
            LookOverCopy.AnsweredLabel(finding with { Status = LookOverFindingStatus.Closed, ClosedReason = LookOverCloseReason.MergedInEditor }));
        Assert.Equal("Not there any more: the 24 holds under a new hold that no boulder uses", LookOverCopy.BulkRemoveLabel(24, onlyCovered: true));
        Assert.Equal("Not there any more: all 131 holds that no boulder uses", LookOverCopy.BulkRemoveLabel(131, onlyCovered: false));
        Assert.Contains("1 boulder (Crimp line) uses the tapped hold", LookOverCopy.ReassignQuestion(finding));
        Assert.Equal("3 of 5 holds removed; the others were answered meanwhile, or a boulder uses them by now.", LookOverCopy.BulkRemoved(new(3, 5)));
        Assert.EndsWith(
            "61 holds were not found on the new photos and are not drawn on the wall.",
            LookOverCopy.BannerHint(new WallLookOverState(true, DateTimeOffset.UtcNow, 3, 80, 80, null, null, true, 4, 0, 61)));
    }

    [Fact]
    public void HoldsThatLookUnchanged_AreOneGroup_WithoutABouldersHold_AndLeaveTheOneByOneList()
    {
        var (a, b) = (Missing(0.1, 0.1) with { LooksUnchanged = true }, Missing(0.2, 0.1) with { LooksUnchanged = true });
        var onBoulder = Missing(0.3, 0.1, Crimp) with { LooksUnchanged = true };
        var changed = Missing(0.4, 0.1);
        var listing = new LookOverListing();

        listing.Take([a, b, onBoulder, changed]);

        Assert.Equal([a.Id, b.Id], listing.LookUnchanged().Select(f => f.Id));
        Assert.Equal([onBoulder.Id, changed.Id], listing.MissingAlone(null).Select(f => f.Id));
        Assert.Equal([onBoulder.Id], listing.MissingAlone(Crimp.Id).Select(f => f.Id));

        // Finishing with scan questions open is said plainly: they leave two holds where there may be one.
        Assert.Null(LookOverCopy.ScanQuestionsLeft(listing.OpenScanQuestions));
        var scan = Missing(0.9, 0.9) with { Kind = LookOverFindingKind.ScanUnsure };
        var withScan = new LookOverListing();
        withScan.Take([a, scan]);
        Assert.Equal(1, withScan.OpenScanQuestions);
        Assert.StartsWith("1 scan question is still open.", LookOverCopy.ScanQuestionsLeft(withScan.OpenScanQuestions));

        // The deck asks the group once, where its first hold would be, and counts it as one question.
        var group = Assert.Single(listing.Groups(null));
        Assert.Equal((LookOverGroupKind.LookUnchanged, a.Id), (group.Kind, group.First.Id));
        Assert.Empty(listing.Groups(Crimp.Id));
        Assert.Equal([onBoulder.Id, a.Id, changed.Id], listing.Queue(LookOverFilter.All, null).Select(f => f.Id));
        Assert.Equal(3, listing.Chips(null).Single(c => c.Filter == LookOverFilter.All).Open);

        Assert.False(listing.CheckingLooks);
        listing.Take([a, b, onBoulder, changed with { LookPending = true }]);
        Assert.True(listing.CheckingLooks);

        // One alone is no group; once answered it leaves the group.
        listing.Take([a, b with { Status = LookOverFindingStatus.Settled, HoldKept = false }, onBoulder, changed]);
        Assert.Empty(listing.LookUnchanged());
        Assert.Contains(a.Id, listing.MissingAlone(null).Select(f => f.Id));
    }

    [Fact]
    public void OldHoldsOnOneNewHold_AreOneGroupFromThreeOn_WithoutABouldersHold()
    {
        var (board, pair) = (Guid.NewGuid(), Guid.NewGuid());
        LookOverFindingView On(Guid other, double x, params LookOverBoulder[] boulders) =>
            Missing(x, 0.5, boulders) with { Kind = LookOverFindingKind.SameSpot, OtherHoldId = other, Covered = true };
        var pockets = new[] { On(board, 0.1), On(board, 0.2), On(board, 0.3) };
        var used = On(board, 0.4, Crimp);
        var twins = new[] { On(pair, 0.6), On(pair, 0.7) };
        var listing = new LookOverListing();

        listing.Take([.. pockets, used, .. twins]);

        var group = Assert.Single(listing.OnOneNewHold());
        Assert.Equal(pockets.Select(f => f.Id).Order(), group.Select(f => f.Id).Order());
        Assert.Equal(twins.Select(f => f.Id).Append(used.Id).Order(), listing.MissingAlone(null).Select(f => f.Id).Order());
        Assert.Equal(LookOverGroupKind.OnOneNewHold, listing.Groups(null).Single().Kind);
        Assert.Equal(4, listing.Queue(LookOverFilter.Missing, null).Count);
    }

    private static LookOverFindingView Missing(double x, double y, params LookOverBoulder[] boulders) =>
        View(LookOverFindingKind.NotFound, boulders) with { HoldKept = true, KeptAtUpdate = true, PanelId = Panel, SpotX = x, SpotY = y };

    private static LookOverFindingView View(LookOverFindingKind kind, params LookOverBoulder[] boulders) =>
        new(Guid.NewGuid(), kind, LookOverFindingStatus.Open, null, 3, Guid.NewGuid(), Guid.NewGuid(), null, null, true, false, null, null, false, boulders, []);
}
