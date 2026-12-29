// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Levels;

/// <summary>A level as a gym enters it, in the order of the table, the easiest first.</summary>
/// <param name="Id">The level that is changed; null for a new one.</param>
/// <param name="Name">What the gym calls it.</param>
/// <param name="From">The easiest grade of the range, whole Font.</param>
/// <param name="To">The hardest; null for a top level that is open.</param>
/// <param name="CountsAs">What a boulder with only this level counts as; an open one always counts as <paramref name="From"/>.</param>
public sealed record GradeLevelRow(Guid? Id, string Name, string From, string? To, string CountsAs);
