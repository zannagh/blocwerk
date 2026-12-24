// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>PUT /api/v1/walls/{wallId}/public/leaderboard</c>.</summary>
public sealed class ShowLeaderboardRequest
{
    /// <summary>Whether visitors of the public wall see its leaderboard.</summary>
    public bool? Shown { get; set; }
}
