// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

public enum TrainingSaveOutcome
{
    Saved = 0,

    /// <summary>Saved meanwhile from another page; nothing was written.</summary>
    Stale = 1,

    /// <summary>Not the caller's, gone, or not a draft any more.</summary>
    NotFound = 2,
}

/// <summary>What a draft save did, and the stamp to send with the next one.</summary>
public sealed record TrainingSaveResult(TrainingSaveOutcome Outcome, int Stamp);
