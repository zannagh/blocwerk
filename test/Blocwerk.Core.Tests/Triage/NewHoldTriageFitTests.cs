// <copyright file="NewHoldTriageFitTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Triage;

/// <summary>
/// A detection dropped as inside an old hold that no detection carries may be that hold found again: at its spot, of about
/// its size and colour. The triage still drops it and reports the fit with what the old photo says there; the session
/// decides how much that counts (off boulders it must look the same, on a boulder hold a person decides).
/// </summary>
public class NewHoldTriageFitTests
{
    private static readonly List<PointPair> Identity =
        [.. Enumerable.Range(0, 4).SelectMany(i => Enumerable.Range(0, 3).Select(j => new PointPair(500 + (i * 1000), 500 + (j * 1000), 500 + (i * 1000), 500 + (j * 1000))))];

    private static readonly TriageLab Orange = new(76, 143, 146);

    [Fact]
    public void AFittingDetection_IsStillDropped_AndReportedAsTheOldHoldFoundAgain()
    {
        var oldId = Guid.NewGuid();
        var detection = new TriageCandidate(Guid.NewGuid(), 2010, 1505, 50, Confident: true, Lab: Orange);
        var fits = new List<TriageFit>();

        var result = NewHoldTriage.Classify(Input(detection, Old(oldId)), Presence(0.9), [], fits);

        Assert.Equal(NewHoldDiscardReason.InsideCarriedHold, result[detection.Id]);
        Assert.Equal([new TriageFit(detection.Id, oldId, 0.9)], fits);
        Assert.True(fits[0].LooksSame);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(null)]
    public void AFitTheOldPhotoDoesNotConfirm_IsReportedWithWhatItSays(double? score)
    {
        var oldId = Guid.NewGuid();
        var detection = new TriageCandidate(Guid.NewGuid(), 2010, 1505, 50, Confident: true, Lab: Orange);
        var fits = new List<TriageFit>();

        NewHoldTriage.Classify(Input(detection, Old(oldId)), score is { } s ? Presence(s) : null, [], fits);

        Assert.Equal([new TriageFit(detection.Id, oldId, score)], fits);
        Assert.False(fits[0].LooksSame);
    }

    [Theory]
    [InlineData("too far from the old hold's spot")]
    [InlineData("a small part of the hold")]
    [InlineData("a hold found again, not a kept one")]
    [InlineData("no colour")]
    public void ADetectionThatDoesNotFit_IsDroppedAsToday_AndNotReported(string why)
    {
        var oldId = Guid.NewGuid();
        var detection = why switch
        {
            "too far from the old hold's spot" => new TriageCandidate(Guid.NewGuid(), 2025, 1500, 40, Confident: true, Lab: Orange),
            "a small part of the hold" => new TriageCandidate(Guid.NewGuid(), 2005, 1500, 12, Confident: true, Lab: Orange),
            "no colour" => new TriageCandidate(Guid.NewGuid(), 2010, 1505, 50, Confident: true),
            _ => new TriageCandidate(Guid.NewGuid(), 2010, 1505, 50, Confident: true, Lab: Orange),
        };
        var old = why == "a hold found again, not a kept one" ? Old(oldId) with { OldHoldId = null } : Old(oldId);
        var fits = new List<TriageFit>();

        var result = NewHoldTriage.Classify(Input(detection, old), Presence(0.9), [], fits);

        Assert.Equal(NewHoldDiscardReason.InsideCarriedHold, result[detection.Id]);
        Assert.Empty(fits);
    }

    /// <summary>An orange old hold no detection carries, radius 60 px, at (2000, 1500).</summary>
    private static TriageOutline Old(Guid id) => new(2000, 1500, 60, Lab: Orange, OldHoldId: id);

    private static Func<IReadOnlyList<PresenceQuery>, IReadOnlyList<double?>> Presence(double score) =>
        q => q.Select(_ => (double?)score).ToList();

    private static NewHoldTriageInput Input(TriageCandidate candidate, TriageOutline carried) =>
        new([candidate], Identity, (4000, 3000), [], CarriedOutlines: [carried]);
}
