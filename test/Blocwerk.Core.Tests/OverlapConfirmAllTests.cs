// <copyright file="OverlapConfirmAllTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests;

/// <summary>
/// "Confirm all remaining ≥ 90%" in the panel overlap stepper: a match whose hold is already linked is left out and said
/// once, and what the first press confirmed is saved before it asks, so a page closed at the question resumes with it.
/// </summary>
public class OverlapConfirmAllTests
{
    private static readonly Guid Panel = Guid.NewGuid();
    private static readonly (Guid A1, Guid A2, Guid A3, Guid A4, Guid B1, Guid B2, Guid B3) H =
        (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

    // Two free sure matches, a sure one onto B1 (taken by the first), and an unsure one.
    private static readonly IReadOnlyList<OverlapProposalDto> Steps =
    [
        Step(H.A1, H.B1, 0.95), Step(H.A2, H.B2, 0.93), Step(H.A3, H.B1, 0.92), Step(H.A4, H.B3, 0.5),
    ];

    [Fact]
    public async Task TheFirstPress_WithAMatchLeftOut_SavesWhatItConfirmed_BeforeItAsks()
    {
        var decisions = new ConfirmedLink?[Steps.Count];
        var calls = new List<string>();
        List<ConfirmedLink>? saved = null;

        var (skipped, finished) = await OverlapConfirmAll.RunAsync(
            Steps, decisions, [], new HashSet<Guid>(), from: 0, skipShown: false, onConfirmed: i => calls.Add($"confirmed {i}"),
            saveProgress: () =>
            {
                calls.Add("save");
                saved = decisions.OfType<ConfirmedLink>().ToList();
                return Task.CompletedTask;
            },
            finish: () =>
            {
                calls.Add("finish");
                return Task.CompletedTask;
            });

        Assert.Equal(["confirmed 0", "confirmed 1", "save"], calls);
        Assert.False(finished);
        Assert.Equal([2], skipped);
        Assert.Equal([(H.A1, H.B1), (H.A2, H.B2)], saved!.Select(l => (l.NeighborHoldId, l.NewHoldId)));
        Assert.Null(decisions[2]);
        Assert.Null(decisions[3]);
    }

    [Fact]
    public async Task TheSecondPress_Finishes_AndLeavesTheTakenOnesUnlinked()
    {
        var decisions = new ConfirmedLink?[Steps.Count];
        var calls = new List<string>();

        var (skipped, finished) = await OverlapConfirmAll.RunAsync(
            Steps, decisions, [], new HashSet<Guid>(), from: 0, skipShown: true, onConfirmed: _ => { },
            saveProgress: () => Record(calls, "save"), finish: () => Record(calls, "finish"));

        Assert.Equal(["finish"], calls);
        Assert.True(finished);
        Assert.Equal([2], skipped);
        Assert.Null(decisions[2]);
    }

    [Fact]
    public async Task AHandMadeLinkTakesAHold_AGoneHoldIsNoSkip_AndWithoutSkipsItFinishesAtOnce()
    {
        var decisions = new ConfirmedLink?[Steps.Count];
        var calls = new List<string>();

        // A hand-made link takes B2, and the neighbour hold of the B1 clash is marked as gone: one clash, one skip.
        var (skipped, finished) = await OverlapConfirmAll.RunAsync(
            Steps, decisions, [new ConfirmedLink(Guid.NewGuid(), H.B2, Moved: false)], new HashSet<Guid> { H.A3 }, from: 0, skipShown: false,
            onConfirmed: _ => { }, saveProgress: () => Record(calls, "save"), finish: () => Record(calls, "finish"));

        Assert.Equal(["save"], calls);
        Assert.Equal([1], skipped);
        Assert.False(finished);

        calls.Clear();
        (skipped, finished) = await OverlapConfirmAll.RunAsync(
            Steps, new ConfirmedLink?[Steps.Count], [], new HashSet<Guid> { H.A3 }, from: 0, skipShown: false,
            onConfirmed: _ => { }, saveProgress: () => Record(calls, "save"), finish: () => Record(calls, "finish"));

        Assert.Equal(["finish"], calls);
        Assert.Empty(skipped);
        Assert.True(finished);
    }

    [Theory]
    [InlineData(1, "1 match was not confirmed: one of its holds is already linked to another hold — here is the first. Decide it, or press confirm all again to leave them unlinked.")]
    [InlineData(3, "3 matches were not confirmed: one of their holds is already linked to another hold — here is the first. Decide it, or press confirm all again to leave them unlinked.")]
    public void TheSkip_SaysHowManyAndWhy(int count, string text) =>
        Assert.Equal(text, OverlapConfirmAll.SkippedText(count));

    private static OverlapProposalDto Step(Guid a, Guid b, double confidence) => new(Panel, a, b, confidence, Moved: false, ResidualPx: 0);

    private static Task Record(List<string> calls, string call)
    {
        calls.Add(call);
        return Task.CompletedTask;
    }
}
