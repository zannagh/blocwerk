// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>What became of a training photo, as its owner's list says it.</summary>
public enum TrainingPhotoStage
{
    /// <summary>Not sent yet, or opened again after it was.</summary>
    NotFinished,

    /// <summary>Sent; no administrator has decided on its newest version.</summary>
    Waiting,

    /// <summary>An administrator let its newest version into training; no download has taken it yet.</summary>
    Approved,

    /// <summary>It was handed over in a download for training. What was trained with it is not known here.</summary>
    Used,

    /// <summary>An administrator kept its newest version out.</summary>
    NotUsed,

    /// <summary>Its owner took it back.</summary>
    TakenBack,
}
