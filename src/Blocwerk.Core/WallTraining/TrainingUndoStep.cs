// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>One merge or split that can still be undone.</summary>
/// <param name="BatchId">What the merge or split answered.</param>
/// <param name="Stamp">The draft's stamp after it: undone only while nothing was saved since.</param>
/// <param name="Before">The labels as they were.</param>
/// <param name="At">When it was made.</param>
public sealed record TrainingUndoStep(Guid BatchId, int Stamp, TrainingLabels Before, DateTimeOffset At);
