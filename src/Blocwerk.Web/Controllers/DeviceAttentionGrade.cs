// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The question of a disputed grade, in Font.</summary>
/// <param name="Lap">The graded number of laps.</param>
/// <param name="SetGrade">The set grade.</param>
/// <param name="MoveTo">The grade most votes give.</param>
public sealed record DeviceAttentionGrade(int Lap, string SetGrade, string MoveTo);
