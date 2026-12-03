// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Health;

/// <summary>What became of a workout's times sent for an activity.</summary>
public enum HealthTimeOutcome
{
    Saved,

    /// <summary>No such activity of the caller.</summary>
    NotFound,

    /// <summary>The caller has not opted in.</summary>
    NotEnabled,

    /// <summary>Somebody typed the length, which wins.</summary>
    TypedLength,

    /// <summary>The activity changed since the phone read it.</summary>
    Stale,

    /// <summary>Another of the caller's activities already has Health times covering part of this span.</summary>
    Overlap,

    /// <summary>The span is empty, too long, in the future or nowhere near the activity, or the effort is off the scale.</summary>
    OutOfRange,
}
