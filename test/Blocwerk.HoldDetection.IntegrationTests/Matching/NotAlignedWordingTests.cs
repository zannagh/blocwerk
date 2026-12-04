// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Recognition.Remote;
using Blocwerk.HoldDetection.Matching;
using OpenCvSharp;

namespace Blocwerk.HoldDetection.Tests.Matching;

/// <summary>
/// The app tells "these photos do not line up" (go on without links between them) from "the worker is unavailable"
/// (stop and retry) only by the matcher's words. This pins them against the matcher the worker runs: when the words
/// change, this fails instead of an update stopping on a pair that can never line up.
/// </summary>
public class NotAlignedWordingTests
{
    [OpenCvFact]
    public void PhotosWithNothingInCommon_FailWithTheWordsTheAppTakesForNotLinedUp()
    {
        using var left = new Mat(600, 800, MatType.CV_8UC3, new Scalar(120, 120, 120));
        using var right = new Mat(600, 800, MatType.CV_8UC3, new Scalar(90, 90, 90));
        MatcherHold[] holds = [new MatcherHold(0, 0.5, 0.5, 0.02)];

        var failure = Assert.Throws<InvalidOperationException>(() =>
            new OpenCvHoldOverlapMatcher().Match(left.ImEncode(".jpg"), holds, right.ImEncode(".jpg"), holds, HoldOverlapDirection.Right));

        // As the app reads it from the worker, the exception's type name first.
        Assert.NotNull(QueuedHoldOverlapMatcher.NotAligned(failure.Message));
        Assert.NotNull(QueuedHoldOverlapMatcher.NotAligned($"{nameof(InvalidOperationException)}: {failure.Message}"));
    }
}
