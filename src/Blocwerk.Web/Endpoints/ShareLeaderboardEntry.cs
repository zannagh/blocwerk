// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// One row of the demo's leaderboard for a share link: a made-up climber's name and numbers, in rank order. No user id,
/// avatar or volume is written, as the boulders document writes none for an outsider.
/// </summary>
/// <param name="Name">The made-up climber's display name.</param>
/// <param name="HardestSendGrade">Their hardest send on the wall, or null without a send.</param>
/// <param name="HardestSendScore">That send's score (flash bonus included).</param>
/// <param name="Score">The wall-scoped rolling boulder rating.</param>
public sealed record ShareLeaderboardEntry(string Name, string? HardestSendGrade, int HardestSendScore, int Score);
