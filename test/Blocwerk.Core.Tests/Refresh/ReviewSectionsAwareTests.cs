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
/// found; an open "may have moved" suggestion asks about its old hold and detection together; an answered item always shows.
/// </summary>
public class ReviewSectionsAwareTests
{
    private static readonly Guid Centre = Guid.NewGuid();
    private static readonly Guid Right = Guid.NewGuid();

    [Theory]
    [InlineData(CarryKind.Carried, false, false)]
    [InlineData(CarryKind.Carried, true, true)]
    [InlineData(CarryKind.Removed, false, true)]
    public void AHoldSeenAtItsSpot_IsNotAskedAsNotFound_UnlessSomeoneAnsweredIt(CarryKind kind, bool confirmed, bool listed)
    {
        var old = Guid.NewGuid();
        var facts = Facts([], new() { [old] = new(kind, null, confirmed, null) }, [], [old]) with { SeenAtSpot = new HashSet<Guid> { old } };

        Assert.Equal(listed, UpdateReviewBuilder.Build(facts).Any(i => i.Key == $"k-{old}"));
    }

    [Fact]
    public void WithoutTheSeenAtSpotSet_EveryNotFoundHoldIsAsked()
    {
        // No set known (a summary from before it was kept, and no match in memory): nothing is hidden on a guess.
        var old = Guid.NewGuid();

        Assert.Contains(UpdateReviewBuilder.Build(Facts([], new() { [old] = new(CarryKind.Carried, null, false, null) }, [], [old])), i => i.Key == $"k-{old}");
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(2, false)]
    public void ASummaryMadeAgainAtApply_KeepsTheSeenAtSpotSet_OnlyWhileTheMatchIsTheSame(int resets, bool kept)
    {
        var seen = new[] { Guid.NewGuid() };
        var summary = new Core.Refresh.RefreshSummary(1, 1, 0, 0, 0, 0, 0, 0, 0, ["Centre panel"], SeenAtSpot: seen);

        Assert.Equal(kept ? seen : null, Core.Refresh.RefreshDecisions.SeenAtSpotAfterReconfirm(summary, resets));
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

    [Fact]
    public void AnAcceptedMayHaveMovedSuggestion_PairsTheHolds_SoNeitherIsAskedOnItsOwn()
    {
        var old = Guid.NewGuid();
        var detection = Staged(Centre);
        var move = new RelocationSuggestion(Guid.NewGuid(), old, detection.Id, 0.8, 0.2, true, RelocationProposalStatus.Accepted);
        var facts = Facts([], new() { [old] = new(CarryKind.Changed, detection.Id, true, null) }, [detection], [old]) with { Relocations = [move] };

        var keys = UpdateReviewBuilder.Build(facts).Select(i => i.Key).ToList();

        Assert.Equal([$"r-{move.Id}"], keys);
    }

    [Fact]
    public void AnItemAlreadyAnswered_IsShownEvenWhileASuggestionCoversIt()
    {
        // Answered "gone" before the suggestion came: the answer still applies, so it stays readable and changeable.
        var old = Guid.NewGuid();
        var detection = Staged(Centre);
        var move = new RelocationSuggestion(Guid.NewGuid(), old, detection.Id, 0.8, 0.2, true, RelocationProposalStatus.Pending);
        var facts = Facts([], new() { [old] = new(CarryKind.Removed, null, true, null) }, [detection], [old]) with { Relocations = [move] };

        var gone = Assert.Single(UpdateReviewBuilder.Build(facts), i => i.Key == $"k-{old}");
        Assert.Equal(ReviewAnswer.Gone, gone.Answer);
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
