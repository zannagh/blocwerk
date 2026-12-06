// <copyright file="ReviewSectionsAwareTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Refresh.Review;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>
/// The review's sections know about each other: a hold kept without a question (seen at its spot) is not asked as not
/// found; an open "may have moved" suggestion asks about its old hold and detection together; a hand-placed card covers its
/// hold on the other panel's photo too.
/// </summary>
public class ReviewSectionsAwareTests
{
    private static readonly Guid Centre = Guid.NewGuid();
    private static readonly Guid Right = Guid.NewGuid();

    [Theory]
    [InlineData(CarryKind.Carried, false)]
    [InlineData(CarryKind.Removed, true)]
    public void AHoldSeenAtItsSpot_IsNotAskedAsNotFound_UnlessSomeoneAnsweredItGone(CarryKind kind, bool listed)
    {
        var old = Guid.NewGuid();
        var facts = Facts([], new() { [old] = new(kind, null, false, null) }, [], [old]) with { SeenAtSpot = new HashSet<Guid> { old } };

        Assert.Equal(listed, UpdateReviewBuilder.Build(facts).Any(i => i.Key == $"k-{old}"));
    }

    [Theory]
    [InlineData(RelocationProposalStatus.Pending, false)]
    [InlineData(RelocationProposalStatus.Dismissed, true)]
    public void AnOpenMayHaveMovedSuggestion_AsksAboutItsHoldsTogether_DismissedTheyAreAskedAgain(RelocationProposalStatus status, bool alone)
    {
        var old = Guid.NewGuid();
        var detection = Staged(Centre);
        var move = new RelocationSuggestion(Guid.NewGuid(), old, detection.Id, 0.8, 0.2, true, status);
        var facts = Facts([], new() { [old] = new(CarryKind.Carried, null, false, null) }, [detection], [old]) with { Relocations = [move] };

        var keys = UpdateReviewBuilder.Build(facts).Select(i => i.Key).ToList();

        Assert.Contains($"r-{move.Id}", keys);
        Assert.Equal(alone, keys.Contains($"k-{old}"));
        Assert.Equal(alone, keys.Contains($"n-{detection.Id}"));
    }

    [Theory]
    [InlineData(32, 206, 175, false)]
    [InlineData(32, 490, 100, true)]
    [InlineData(150, 206, 175, true)]
    public void AHandPlacedCard_CoversItsHoldOnTheOtherPhoto_ButNotASmallerHoldOnItOrOneFarOff(double apartMm, double cardMm, double otherMm, bool asked)
    {
        var old = Guid.NewGuid();
        var merged = Staged(Right) with { FacetId = "0", PlaneAMm = 1754, PlaneBMm = 1525, WidthMm = cardMm, HeightMm = 113 };
        var twin = Staged(Centre) with { FacetId = "0", PlaneAMm = 1754 + apartMm, PlaneBMm = 1525, WidthMm = otherMm, HeightMm = 110 };
        var card = new WallUpdateException { Kind = UpdateExceptionKind.MatchedToHandPlaced, OldHoldId = old, StagedHoldId = merged.Id, PanelId = Right };

        var keys = UpdateReviewBuilder.Build(Facts([card], new() { [old] = new(CarryKind.Carried, merged.Id, false, null) }, [merged, twin], [old]))
            .Select(i => i.Key).ToList();

        Assert.Contains($"c-{card.Id}", keys);
        Assert.Equal(asked, keys.Contains($"n-{twin.Id}"));
    }

    private static StagedFact Staged(Guid panel) => new(Guid.NewGuid(), panel, 0.5, 0.5, 0.02, 0.95, null, null, false);

    private static UpdateReviewFacts Facts(
        List<WallUpdateException> cards, Dictionary<Guid, CarryFact> carry, List<StagedFact> staged, Guid[] oldIds) =>
        new(
            [new ReviewPanel(Centre, 0, 0, "Centre panel"), new ReviewPanel(Right, 1, 0, "Right panel")],
            Centre,
            cards,
            carry,
            new Dictionary<Guid, bool>(),
            new HashSet<Guid>(),
            new HashSet<Guid>(),
            staged,
            oldIds.ToDictionary(id => id, id => new OldHoldFact(id, "grey", Centre, true)),
            new Dictionary<Guid, IReadOnlyList<string>>(),
            new Dictionary<(Guid, ReviewSubject), WallUpdateReviewAnswer>(),
            [],
            new Dictionary<Guid, (int, int)> { [Centre] = (1000, 1000), [Right] = (1000, 1000) },
            new Dictionary<Guid, string>());
}
