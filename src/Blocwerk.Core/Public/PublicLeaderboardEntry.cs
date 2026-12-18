// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>One row of a wall's leaderboard as a visit shows it: the score under the visit's identity, and no user id.</summary>
/// <param name="Name">The person's name, or this visit's pseudonym.</param>
/// <param name="Hidden">True when the name is a pseudonym.</param>
/// <param name="AvatarHandle">This visit's handle of the picture, or null.</param>
/// <param name="HardestSendGrade">The hardest send's grade.</param>
/// <param name="HardestSendScore">The hardest send's score.</param>
/// <param name="Score">The score.</param>
public sealed record PublicLeaderboardEntry(
    string Name, bool Hidden, string? AvatarHandle, string? HardestSendGrade, int HardestSendScore, int Score);
