// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.WallTraining;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Recognition.Live;

/// <summary>
/// One attempt at one photo, as the recognition reports it: boxes at once, outlines part by part in any order. Readers get
/// copies. It also logs how long each step took, once, at the end.
/// </summary>
public sealed class RecognitionPreviewRun : IDisposable
{
    private readonly Guid subject;
    private readonly TimeProvider time;
    private readonly ILogger? logger;
    private readonly DateTimeOffset startedAt;
    private readonly Lock gate = new();
    private RecognitionPreviewHold[] holds = [];
    private LiveHoldColors? colors;
    private RecognitionPreviewStage stage = RecognitionPreviewStage.Detecting;
    private DateTimeOffset? detectedAt;
    private DateTimeOffset? firstPartAt;
    private DateTimeOffset? savingAt;
    private DateTimeOffset? savedAt;
    private DateTimeOffset? endedAt;
    private int version = 1;
    private int parts;
    private int directions;
    private bool goesOn;

    internal RecognitionPreviewRun(Guid subject, TimeProvider time, ILogger? logger)
    {
        this.subject = subject;
        this.time = time;
        this.logger = logger;
        startedAt = time.GetUtcNow();
    }

    /// <summary>Gets the attempt's id.</summary>
    public Guid Attempt { get; } = Guid.NewGuid();

    /// <summary>Gets when it ended, or null.</summary>
    internal DateTimeOffset? EndedAt
    {
        get
        {
            lock (gate)
            {
                return endedAt;
            }
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        End(RecognitionPreviewStage.Failed);
        colors?.Dispose();
    }

    private Func<bool>? mayReadColours;

    /// <summary>Colours are read from the photo only while <paramref name="may"/> says so, asked before each read.</summary>
    internal void ReadColoursOnlyWhile(Func<bool> may) => mayReadColours = may;

    /// <summary>The holds were found.</summary>
    /// <param name="detected">The detector's holds; their order is their number.</param>
    /// <param name="photo">The photo, for the boxes the detector left out and for the colours.</param>
    internal void Detected(IReadOnlyList<DetectedHold> detected, byte[] photo)
    {
        if (mayReadColours?.Invoke() != false)
        {
            colors ??= new LiveHoldColors(photo, logger);
        }

        var (width, height) = ImagePixelLimit.ReadSize(photo) is { Width: > 0, Height: > 0 } size ? size : (1, 1);
        double side = Math.Max(width, height);
        lock (gate)
        {
            if (endedAt is not null)
            {
                return;
            }

            detectedAt = time.GetUtcNow();
            stage = RecognitionPreviewStage.Outlining;
            version++;
            holds =
            [
                .. detected.Select((d, i) => new RecognitionPreviewHold(
                    i,
                    d.X,
                    d.Y,
                    d.BoxWidth ?? 2 * d.Radius * side / width,
                    d.BoxHeight ?? 2 * d.Radius * side / height,
                    string.Equals(d.Color, TrainingProposalBuilder.VolumeColor, StringComparison.OrdinalIgnoreCase),
                    false,
                    null,
                    null,
                    null,
                    version)),
            ];
        }
    }

    /// <summary>Whether <paramref name="seeds"/> outlines are those of the holds shown, so that a seed's index is its hold's number.</summary>
    internal bool Shows(int seeds)
    {
        lock (gate)
        {
            return endedAt is null && seeds > 0 && holds.Length == seeds;
        }
    }

    /// <summary>A part of the outlines is there.</summary>
    /// <param name="part">The holds' numbers.</param>
    /// <param name="outlines">Their outlines, in the same order.</param>
    internal void Outlined(IReadOnlyList<int> part, IReadOnlyList<HoldOutlineResult> outlines)
    {
        // The colours are read before the lock: readers do not wait for them.
        // Asked once for the batch, not once per outline.
        var mayRead = part.Count == outlines.Count && mayReadColours?.Invoke() != false;
        var seen = part.Count != outlines.Count ? [] : outlines.Select(o => mayRead ? colors?.Of(o) : null).ToList();
        lock (gate)
        {
            if (endedAt is not null || part.Count != outlines.Count || part.Any(i => i >= holds.Length))
            {
                return;
            }

            firstPartAt ??= time.GetUtcNow();
            parts++;
            version++;
            for (var k = 0; k < part.Count; k++)
            {
                var outline = outlines[k];
                var contour = outline.ShapePoints is { Count: >= 3 };
                holds[part[k]] = holds[part[k]] with
                {
                    Traced = true,
                    Shape = contour ? [.. outline.ShapePoints!] : null,
                    ShapeHoles = contour && outline.ShapeHoles is { Count: > 0 } rings ? [.. rings] : null,
                    Color = seen[k],
                    Version = version,
                };
            }
        }
    }

    /// <summary>Everything is recognised and about to be stored.</summary>
    internal void Saving()
    {
        lock (gate)
        {
            if (endedAt is null)
            {
                savingAt = time.GetUtcNow();
                stage = RecognitionPreviewStage.Saving;
                version++;
            }
        }
    }

    /// <summary>The result is stored, and directions are asked for <paramref name="count"/> holds.</summary>
    internal void Directing(int count)
    {
        lock (gate)
        {
            if (endedAt is null)
            {
                savedAt = time.GetUtcNow();
                stage = RecognitionPreviewStage.Directing;
                directions = count;
                version++;
            }
        }
    }

    /// <summary>The model has answered for some holds.</summary>
    /// <param name="answers">The holds' numbers, the directions and how sure they are.</param>
    internal void Directed(IReadOnlyList<(int Number, ShapePoint Pull, double Certainty)> answers)
    {
        lock (gate)
        {
            if (endedAt is not null)
            {
                return;
            }

            version++;
            foreach (var (number, pull, certainty) in answers.Where(a => a.Number < holds.Length))
            {
                holds[number] = holds[number] with { ProposedPull = pull, ProposedPullCertainty = certainty, Version = version };
            }
        }
    }

    /// <summary>The result is stored.</summary>
    internal void Done() => End(RecognitionPreviewStage.Done);

    /// <summary>Nobody waits any longer, but more directions are still being stored.</summary>
    internal void LetGo() => End(RecognitionPreviewStage.Done, more: true);

    internal RecognitionPreview Read(int since)
    {
        lock (gate)
        {
            return new RecognitionPreview(
                Attempt,
                version,
                stage,
                holds.Count(h => !h.Volume),
                holds.Count(h => h.Volume),
                holds.Count(h => h.Traced),
                [.. holds.Where(h => h.Version > since)],
                directions,
                holds.Count(h => h.ProposedPull is not null),
                goesOn);
        }
    }

    private void End(RecognitionPreviewStage how, bool more = false)
    {
        int found;
        lock (gate)
        {
            if (endedAt is not null)
            {
                return;
            }

            endedAt = time.GetUtcNow();
            stage = how;
            goesOn = more;
            version++;
            found = holds.Length;
            if (how == RecognitionPreviewStage.Failed)
            {
                holds = [];
            }
        }

        // Read by whoever wants to know how long people wait; "outlines" holds the wait for a worker too.
        logger?.LogInformation(
            "Recognition of a photo ({Subject}) ended {Stage}: {Holds} holds, detection {DetectionMs} ms, outlines {OutlineMs} ms in {Parts} parts (first after {FirstPartMs} ms), saving {SavingMs} ms",
            subject, how, found, Ms(startedAt, detectedAt), Ms(detectedAt, savingAt), parts, Ms(detectedAt, firstPartAt), Ms(savingAt, savedAt ?? endedAt));
    }

    private static long? Ms(DateTimeOffset? from, DateTimeOffset? to) => (long?)(to - from)?.TotalMilliseconds;
}
