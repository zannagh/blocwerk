// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>
/// Reads and stores which panel wins when linked holds disagree. Wall admin only, never from a kiosk tablet. Storing
/// it changes no hold: <see cref="LinkedHoldSync"/> reads it the next time it reconciles.
/// </summary>
public interface ILinkedHoldWinnerService
{
    /// <summary>Reads the setting and the panels to choose from.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The setting.</returns>
    Task<LinkedHoldWinnerSetting> GetAsync(Guid wallId, CancellationToken ct = default);

    /// <summary>Stores the winner cell; null goes back to the default (the centre panel).</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="cell">The cell of a live panel of this wall, or null.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task.</returns>
    Task SetAsync(Guid wallId, (int Col, int Row)? cell, CancellationToken ct = default);
}
