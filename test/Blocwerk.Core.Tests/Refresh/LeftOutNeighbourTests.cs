// <copyright file="LeftOutNeighbourTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Refresh.Review;
using Blocwerk.Web.Components.Shared.Refresh.Review;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>
/// Left-out detections (D-2026-12-06i): one seen on the neighbouring photo is handled without a question unless it may be
/// a missed hold (confident and uncovered) or someone answered it; every left-out card says why it was skipped.
/// </summary>
public class LeftOutNeighbourTests
{
    private static readonly Guid Centre = Guid.NewGuid();
    private static readonly Guid Right = Guid.NewGuid();

    [Theory]
    [InlineData(0.30, false, false)]
    [InlineData(0.99, false, true)]
    [InlineData(0.30, true, true)]
    public void ASeenOnTheNeighbourLeftOut_IsAskedOnlyWhenItMayBeMissed_OrWasAnswered(double confidence, bool answered, bool asked)
    {
        var detection = new StagedFact(Guid.NewGuid(), Right, 0.5, 0.5, 0.02, confidence, nameof(NewHoldDiscardReason.SeenOnNeighbourPanel), null, false);
        var answers = new Dictionary<(Guid, ReviewSubject), WallUpdateReviewAnswer>();
        if (answered)
        {
            answers[(detection.Id, ReviewSubject.LeftOut)] = new WallUpdateReviewAnswer { HoldId = detection.Id, Subject = ReviewSubject.LeftOut, Answer = ReviewAnswer.LeaveOut };
        }

        var items = UpdateReviewBuilder.Build(Facts(detection, answers));

        Assert.Equal(asked, items.Any(i => i.Key == $"d-{detection.Id}"));
    }

    [Fact]
    public void ALeftOutForAnotherReason_IsStillAsked()
    {
        var detection = new StagedFact(Guid.NewGuid(), Right, 0.5, 0.5, 0.02, 0.30, nameof(NewHoldDiscardReason.OnMarker), null, false);

        Assert.Contains(UpdateReviewBuilder.Build(Facts(detection, [])), i => i.Key == $"d-{detection.Id}");
    }

    [Fact]
    public void EveryLeftOutCard_SaysWhyItWasSkipped()
    {
        var detection = new StagedFact(Guid.NewGuid(), Right, 0.5, 0.5, 0.02, 0.99, nameof(NewHoldDiscardReason.SeenOnNeighbourPanel), null, false);
        var item = Assert.Single(UpdateReviewBuilder.Build(Facts(detection, [])));

        Assert.Equal("Skipped because it is seen on the other panel · detector confidence 0.99 · may be a missed hold", ReviewCopy.SkipLine(item));
        Assert.Null(ReviewCopy.SkipLine(item with { Group = ReviewGroup.NewHold }));
    }

    private static UpdateReviewFacts Facts(StagedFact detection, Dictionary<(Guid, ReviewSubject), WallUpdateReviewAnswer> answers) =>
        new(
            [new ReviewPanel(Centre, 0, 0, "Centre panel"), new ReviewPanel(Right, 1, 0, "Right panel")],
            Centre,
            [],
            new Dictionary<Guid, CarryFact>(),
            new Dictionary<Guid, bool>(),
            new HashSet<Guid> { detection.Id },
            new HashSet<Guid>(),
            [detection],
            new Dictionary<Guid, OldHoldFact>(),
            new Dictionary<Guid, IReadOnlyList<string>>(),
            answers,
            [],
            new Dictionary<Guid, (int, int)> { [Centre] = (1000, 1000), [Right] = (1000, 1000) },
            new Dictionary<Guid, string>());
}
