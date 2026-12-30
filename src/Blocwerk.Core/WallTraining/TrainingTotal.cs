// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>What all users' training photos take together.</summary>
/// <param name="MaxBytes">The limit; 0 or less: none.</param>
public sealed record TrainingTotal(int Photos, long Bytes, long MaxBytes)
{
    private const double MarkedFrom = 0.8;

    public bool Limited => MaxBytes > 0;

    /// <summary>No new photo is taken.</summary>
    public bool Full => Limited && Bytes >= MaxBytes;

    /// <summary>From 80 percent on: the administration marks it, so that there is time to act.</summary>
    public bool NearlyFull => Limited && Bytes >= MaxBytes * MarkedFrom;

    public bool HasRoomFor(long incomingBytes) => !Limited || (!Full && Bytes + Math.Max(0, incomingBytes) <= MaxBytes);
}
