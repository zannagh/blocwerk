// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Endpoints;

/// <summary>One row of a public wall's leaderboard.</summary>
/// <param name="Name">The person's name, or this answer's made-up one.</param>
/// <param name="MadeUp">True when the name is made up.</param>
/// <param name="HardestSend">The grade of their hardest send.</param>
/// <param name="Score">Their score.</param>
public sealed record VisitorScoreRow(string Name, bool MadeUp, string? HardestSend, int Score);
