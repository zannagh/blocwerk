// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Allowances;

/// <summary>A person's home walls.</summary>
/// <param name="HomeWalls">How many they own.</param>
/// <param name="Allowed">How many they may own; null for no limit.</param>
/// <param name="Request">Their newest request for one more, or null.</param>
public sealed record WallAllowance(int HomeWalls, int? Allowed, WallRequestView? Request)
{
    /// <summary>Gets a value indicating whether another home wall can be added now.</summary>
    public bool MayAdd => Allowed is null || HomeWalls < Allowed;
}
