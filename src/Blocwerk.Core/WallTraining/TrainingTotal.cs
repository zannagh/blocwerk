// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>What all users' training photos take together.</summary>
/// <param name="MaxBytes">The limit; 0 or less: none.</param>
/// <param name="GuestBytes">Of <paramref name="Bytes"/>, what visitors without an account hold.</param>
/// <param name="GuestMaxBytes">The limit of all visitors together; 0 or less: none of their own.</param>
public sealed record TrainingTotal(int Photos, long Bytes, long MaxBytes, long GuestBytes = 0, long GuestMaxBytes = 0)
{
    private const double MarkedFrom = 0.8;

    /// <summary>What products' 3D shapes take on the same volume, and may.</summary>
    public long ShapeBytes { get; init; }

    public long ShapeMaxBytes { get; init; }

    public bool Limited => MaxBytes > 0;

    /// <summary>No new photo is taken.</summary>
    public bool Full => Limited && Bytes >= MaxBytes;

    /// <summary>From 80 percent on: the administration marks it, so that there is time to act.</summary>
    public bool NearlyFull => Limited && Bytes >= MaxBytes * MarkedFrom;

    public bool HasGuestRoomFor(long incomingBytes) =>
        GuestMaxBytes <= 0 || (GuestBytes < GuestMaxBytes && GuestBytes + Math.Max(0, incomingBytes) <= GuestMaxBytes);

    public bool HasRoomFor(long incomingBytes) => !Limited || (!Full && Bytes + Math.Max(0, incomingBytes) <= MaxBytes);
}
