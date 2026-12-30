// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Recognition.Live;

/// <summary>
/// One hold as the recognition sees it so far: its box, and its outline once traced. It is no stored hold: the id only counts
/// within its attempt, and the stored outline can differ a little, because overlaps are cleaned up at the end.
/// </summary>
/// <param name="Id">The hold's number in this attempt.</param>
/// <param name="X">Centre across the photo, 0..1.</param>
/// <param name="Y">Centre down the photo, 0..1.</param>
/// <param name="Width">The box's width as a share of the photo's width.</param>
/// <param name="Height">The box's height as a share of the photo's height.</param>
/// <param name="Volume">Whether the detector took it for a volume.</param>
/// <param name="Traced">Whether its outline was looked for; without a <paramref name="Shape"/> none was found and it stays a circle.</param>
/// <param name="Shape">The outline as offsets from the centre, or null.</param>
/// <param name="ShapeHoles">The outline's inner rings, or null.</param>
/// <param name="Color">The colour its pixels look like, once traced, as a palette key; null when it is not clear.</param>
/// <param name="Version">The preview's version at which this hold last changed.</param>
/// <param name="ProposedPull">The suggested pull direction as an offset from the centre, once the model has answered; else null.</param>
/// <param name="ProposedPullCertainty">How sure it is, 0 to 20; null without an answer.</param>
public sealed record RecognitionPreviewHold(
    int Id,
    double X,
    double Y,
    double Width,
    double Height,
    bool Volume,
    bool Traced,
    IReadOnlyList<ShapePoint>? Shape,
    IReadOnlyList<IReadOnlyList<ShapePoint>>? ShapeHoles,
    string? Color,
    int Version,
    ShapePoint? ProposedPull = null,
    double? ProposedPullCertainty = null);
