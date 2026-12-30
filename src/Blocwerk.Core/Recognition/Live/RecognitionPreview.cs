// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Recognition.Live;

/// <summary>What a reader gets of a running recognition: where it is, and the holds that changed since the version it had.</summary>
/// <param name="Attempt">The attempt; another one than before means: forget every hold and start over.</param>
/// <param name="Version">Counts up with every change; hand it back as "since" to get only what is new.</param>
/// <param name="Stage">What is being done.</param>
/// <param name="HoldCount">The holds found, without the volumes.</param>
/// <param name="VolumeCount">The volumes found.</param>
/// <param name="TracedCount">The holds and volumes whose outline was looked for.</param>
/// <param name="Holds">The holds and volumes that changed, each complete.</param>
/// <param name="DirectionCount">The holds a pull direction is wanted for; 0 while (or because) none is suggested.</param>
/// <param name="DirectedCount">Those of them the model has answered for.</param>
/// <param name="DirectionsGoOn">It is done for whoever watches, but the missing directions are still being looked for and stored.</param>
public sealed record RecognitionPreview(
    Guid Attempt,
    int Version,
    RecognitionPreviewStage Stage,
    int HoldCount,
    int VolumeCount,
    int TracedCount,
    IReadOnlyList<RecognitionPreviewHold> Holds,
    int DirectionCount = 0,
    int DirectedCount = 0,
    bool DirectionsGoOn = false)
{
    /// <summary>
    /// The same for somebody who may not edit the holds: no suggested direction, and no word that any is looked for. The holds are
    /// stored by then, so for them it is over.
    /// </summary>
    /// <returns>The preview without directions.</returns>
    public RecognitionPreview WithoutDirections() => this with
    {
        Stage = Stage == RecognitionPreviewStage.Directing ? RecognitionPreviewStage.Done : Stage,
        Holds = [.. Holds.Select(h => h with { ProposedPull = null, ProposedPullCertainty = null })],
        DirectionCount = 0,
        DirectedCount = 0,
        DirectionsGoOn = false,
    };
}
