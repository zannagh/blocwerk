// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.WallTraining;

/// <summary>A project's labels as its owner edits them.</summary>
/// <param name="Labels">The saved draft.</param>
/// <param name="Stamp">Hand it back with the next save; a save made from an older stamp is refused.</param>
/// <param name="Detection">How far the detector is.</param>
/// <param name="DetectionError">Why detection failed, for the owner.</param>
/// <param name="Editable">Whether the owner may change it now.</param>
/// <param name="CanRetry">Whether detection failed and may run again: not once it was given up.</param>
/// <param name="Unchecked">The holds nobody vouched for yet, those the detector was unsure of first: they would not be used as labels.</param>
public sealed record TrainingDraft(
    TrainingLabels Labels,
    int Stamp,
    TrainingDetectionState Detection,
    string? DetectionError,
    bool Editable,
    bool CanRetry = false,
    IReadOnlyList<Guid>? Unchecked = null);
