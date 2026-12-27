// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Sessions;

/// <summary>
/// Changes the day, start or length of one of the caller's sessions added afterwards. Its climbs move with it, each keeping
/// its distance from the start; one that would fall after a shorter end is held at the end.
/// </summary>
public interface IPastSessionChangeService
{
    /// <summary>Moves the session to <paramref name="start"/> with <paramref name="minutes"/>; null for one that is not the caller's.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="start">The new start, an instant.</param>
    /// <param name="minutes">The new length.</param>
    /// <param name="ct">Cancels the change.</param>
    /// <returns>What changed, or null.</returns>
    Task<PastSessionChanged?> ChangeAsync(Guid sessionId, DateTimeOffset start, int minutes, CancellationToken ct = default);
}
