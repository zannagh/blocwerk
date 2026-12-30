// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.WallTraining;

/// <summary>A project in its owner's list. <paramref name="Stage"/> and <paramref name="Note"/> are only filled in there.</summary>
public sealed record TrainingProjectItem(
    Guid Id,
    string Title,
    TrainingProjectState State,
    TrainingDetectionState Detection,
    DateTimeOffset CreatedAt,
    long StoredBytes,
    TrainingPhotoStage? Stage = null,
    TrainingPhotoNote Note = TrainingPhotoNote.None);
