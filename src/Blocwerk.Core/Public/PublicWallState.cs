// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>What the owner's "public wall" setting shows for one wall.</summary>
/// <param name="Available">
/// True when the caller may change the setting: the caller owns the wall, the wall is not the demo, and the instance
/// switch is on or the wall is still flagged from when it was. False hides the setting.
/// </param>
/// <param name="IsPublicNow">Whether the wall is flagged public; always false when the setting is not available.</param>
/// <param name="SwitchedOn">
/// False when the instance switch is off: the wall is flagged from before, nobody reads it without an account now, and
/// the owner can only make it private (so it stays private if the switch comes back).
/// </param>
/// <param name="LeaderboardShown">Whether visitors of the public wall see its leaderboard.</param>
public sealed record PublicWallState(bool Available, bool IsPublicNow, bool SwitchedOn = true, bool LeaderboardShown = false)
{
    /// <summary>Gets the state that hides the setting.</summary>
    public static PublicWallState Hidden { get; } = new(false, false);
}
