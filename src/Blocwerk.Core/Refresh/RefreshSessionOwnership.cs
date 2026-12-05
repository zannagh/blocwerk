// <copyright file="RefreshSessionOwnership.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Refresh;

/// <summary>
/// Whether an open update session belongs to a wall update run ("Update wall"): the run is not finished (up to
/// <see cref="WallRefreshStatus.Applying"/>, as the scan import counts an open run) and has recorded that session as its
/// own. Such a session is the run's work: it is not a step-by-step update to continue, finish or discard.
/// </summary>
public static class RefreshSessionOwnership
{
    /// <summary>Whether <paramref name="run"/> owns the session <paramref name="sessionId"/>.</summary>
    /// <param name="run">The wall's current run, or null.</param>
    /// <param name="sessionId">The open session.</param>
    /// <returns>True when the run is open and recorded that session.</returns>
    public static bool Owns(WallRefreshView? run, Guid sessionId) =>
        run is { Status: <= WallRefreshStatus.Applying } && run.UpdateSessionId == sessionId;
}
