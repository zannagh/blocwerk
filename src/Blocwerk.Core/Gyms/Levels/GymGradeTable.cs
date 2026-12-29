// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Gyms.Levels;

/// <summary>A gym's table of levels.</summary>
/// <param name="IsOn">Whether the gym grades in them.</param>
/// <param name="Levels">All levels, the easiest first, retired ones too.</param>
public sealed record GymGradeTable(bool IsOn, IReadOnlyList<GymGradeLevel> Levels);
