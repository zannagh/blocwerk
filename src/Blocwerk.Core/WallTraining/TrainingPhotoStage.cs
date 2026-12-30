// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>What became of a training photo, as its owner's list says it.</summary>
public enum TrainingPhotoStage
{
    /// <summary>Not sent yet, or opened again while no version of it is approved.</summary>
    NotFinished,

    /// <summary>Sent; no version is approved, and no administrator has decided on the newest.</summary>
    Waiting,

    /// <summary>An administrator let a version into training; no download has taken the photo yet.</summary>
    Approved,

    /// <summary>It was handed over in a download for training. What was trained with it is not known here.</summary>
    Used,

    /// <summary>No version is approved, and an administrator kept the newest out.</summary>
    NotUsed,

    /// <summary>Its owner took it back.</summary>
    TakenBack,
}
