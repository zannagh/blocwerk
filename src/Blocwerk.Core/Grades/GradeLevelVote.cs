// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Grades;

/// <summary>How many people gave a boulder one of the gym's own grades.</summary>
/// <param name="Id">The level.</param>
/// <param name="Name">What the gym calls it.</param>
/// <param name="Count">The votes. One by grade counts for the level that fits.</param>
public sealed record GradeLevelVote(Guid Id, string Name, int Count);
