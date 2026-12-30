// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Recognition.Live;
using Blocwerk.Core.Tests.HoldColors;
using Blocwerk.Core.Tests.WallTraining;

namespace Blocwerk.Core.Tests.LiveRecognition;

/// <summary>The preview of a running recognition: what a reader gets, and when it is empty.</summary>
public sealed class RecognitionPreviewsTests
{
    private static readonly byte[] Photo = HoldColorTestPhoto.BuildJpeg((0.5, 0.5, 0.03, HoldColorTestPhoto.Red));

    private readonly MutableTestClock clock = new(new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero));
    private readonly Guid wall = Guid.NewGuid();

    [Fact]
    public void AReader_GetsTheBoxesOnce_ThenOnlyWhatChanged()
    {
        var previews = new RecognitionPreviews(clock);
        using var run = previews.Begin(wall);
        var first = previews.Read(wall)!;
        Assert.Equal((RecognitionPreviewStage.Detecting, 0), (first.Stage, first.Holds.Count));

        run.Detected([Hold(0.5, 0.5), Hold(0.2, 0.2), Hold(0.8, 0.8, "white")], Photo);
        var boxes = previews.Read(wall, first.Attempt, first.Version)!;
        Assert.Equal((RecognitionPreviewStage.Outlining, 2, 1, 0), (boxes.Stage, boxes.HoldCount, boxes.VolumeCount, boxes.TracedCount));
        Assert.Equal([0, 1, 2], boxes.Holds.Select(h => h.Id));
        Assert.Equal((0.1, 0.08), (boxes.Holds[0].Width, boxes.Holds[0].Height));
        Assert.Empty(previews.Read(wall, boxes.Attempt, boxes.Version)!.Holds);

        // Parts come in any order.
        run.Outlined([2, 0], [TrainingLabelSamples.Outline(0.8, 0.8), TrainingLabelSamples.Outline(0.5, 0.5)]);
        var part = previews.Read(wall, boxes.Attempt, boxes.Version)!;
        Assert.Equal([0, 2], part.Holds.Select(h => h.Id));
        Assert.All(part.Holds, h => Assert.True(h.Traced && h.Shape!.Count == 4));
        Assert.Equal("red", part.Holds[0].Color);
        Assert.Equal(2, part.TracedCount);
    }

    [Fact]
    public void ANewAttempt_ReplacesTheOldOne_WhoseLateResultIsNotShown()
    {
        var previews = new RecognitionPreviews(clock);
        using var old = previews.Begin(wall);
        old.Detected([Hold(0.5, 0.5)], Photo);
        var seen = previews.Read(wall)!;

        using var next = previews.Begin(wall);
        old.Outlined([0], [TrainingLabelSamples.Outline(0.5, 0.5)]);
        next.Detected([Hold(0.2, 0.2), Hold(0.3, 0.3)], Photo);

        var now = previews.Read(wall, seen.Attempt, 100)!;
        Assert.NotEqual(seen.Attempt, now.Attempt);
        Assert.Equal(2, now.Holds.Count);
        Assert.Equal(0, now.TracedCount);
    }

    [Fact]
    public void WithoutAResult_ItFailedAndIsEmpty_AndIsForgottenLater()
    {
        var previews = new RecognitionPreviews(clock);
        using (var run = previews.Begin(wall))
        {
            run.Detected([Hold(0.5, 0.5)], Photo);
        }

        var failed = previews.Read(wall)!;
        Assert.Equal((RecognitionPreviewStage.Failed, 0, 0), (failed.Stage, failed.HoldCount, failed.Holds.Count));

        clock.Advance(RecognitionPreviews.KeptAfterEnd + TimeSpan.FromSeconds(1));
        Assert.Null(previews.Read(wall));
        Assert.Null(previews.Read(Guid.NewGuid()));
    }

    [Fact]
    public void TheEnd_IsLoggedOnce_WithTheTimes()
    {
        var logger = new CapturingLogger<RecognitionPreviews>();
        var previews = new RecognitionPreviews(clock, logger);
        using (var run = previews.Begin(wall))
        {
            clock.Advance(TimeSpan.FromSeconds(6));
            run.Detected([Hold(0.5, 0.5)], Photo);
            clock.Advance(TimeSpan.FromSeconds(9));
            run.Outlined([0], [TrainingLabelSamples.Outline(0.5, 0.5)]);
            run.Saving();
            clock.Advance(TimeSpan.FromSeconds(1));
            run.Done();
        }

        Assert.Equal(RecognitionPreviewStage.Done, previews.Read(wall)!.Stage);
        var line = Assert.Single(logger.Lines).Message;
        Assert.Contains("detection 6000 ms, outlines 9000 ms in 1 parts (first after 9000 ms), saving 1000 ms", line);
    }

    [Fact]
    public void AHoldWithoutABox_GetsTheSquareAroundItsRadius()
    {
        var previews = new RecognitionPreviews(clock);
        using var run = previews.Begin(wall);
        run.Detected([new DetectedHold(0.5, 0.5, 0.05, null, 0.9)], CaptureScenario.FlatJpeg(0, 400, 200));

        var hold = Assert.Single(previews.Read(wall)!.Holds);
        Assert.Equal(0.1, hold.Width, 6);
        Assert.Equal(0.2, hold.Height, 6);
    }

    private static DetectedHold Hold(double x, double y, string? color = null) => new(x, y, 0.05, color, 0.9, 0.1, 0.08);
}
