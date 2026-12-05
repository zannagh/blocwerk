// <copyright file="TriageFitSelectionTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Triage;

/// <summary>The guards against a second link: which fits the session may take.</summary>
public class TriageFitSelectionTests
{
    private static readonly Guid OldA = Guid.NewGuid();
    private static readonly Guid OldB = Guid.NewGuid();
    private static readonly Guid DetectionA = Guid.NewGuid();
    private static readonly Guid DetectionB = Guid.NewGuid();

    [Fact]
    public void OneDetectionFittingOneKeptHold_IsTaken()
    {
        var fit = new TriageFit(DetectionA, OldA, 0.9);

        Assert.Equal([fit], Select([fit]));
    }

    [Fact]
    public void TwoDetectionsFittingOneKeptHold_TakeNeither()
    {
        Assert.Empty(Select([new TriageFit(DetectionA, OldA, 0.9), new TriageFit(DetectionB, OldA, 0.8)]));
    }

    [Fact]
    public void OneDetectionFittingTwoOldHolds_TakesNeither()
    {
        Assert.Empty(Select([new TriageFit(DetectionA, OldA, 0.9), new TriageFit(DetectionA, OldB, 0.8)]));
    }

    [Fact]
    public void ADetectionThatIsAlreadyATwin_IsNotTaken()
    {
        Assert.Empty(Select([new TriageFit(DetectionA, OldA, 0.9)], twins: [DetectionA]));
    }

    [Fact]
    public void AnOldHoldALookFindingSpeaksAbout_IsNotTaken()
    {
        Assert.Empty(Select([new TriageFit(DetectionA, OldA, 0.9)], spoken: [OldA]));
    }

    [Fact]
    public void AnOldHoldTheMatcherFoundATwinFor_IsNotTaken()
    {
        Assert.Empty(TriageFitSelection.Select([new TriageFit(DetectionA, OldA, 0.9)], new HashSet<Guid>(), new HashSet<Guid>(), new HashSet<Guid>()));
    }

    [Fact]
    public void ADoubleFitElsewhere_DoesNotBlockAPlainOne()
    {
        var plain = new TriageFit(DetectionB, OldB, 0.9);

        Assert.Equal([plain], Select([new TriageFit(DetectionA, OldA, 0.9), new TriageFit(Guid.NewGuid(), OldA, 0.9), plain]));
    }

    private static List<TriageFit> Select(IEnumerable<TriageFit> fits, IEnumerable<Guid>? twins = null, IEnumerable<Guid>? spoken = null) =>
        TriageFitSelection.Select(fits, new HashSet<Guid> { OldA, OldB }, (twins ?? []).ToHashSet(), (spoken ?? []).ToHashSet());
}
