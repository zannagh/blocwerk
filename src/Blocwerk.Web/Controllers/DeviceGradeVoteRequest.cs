// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>PUT …/grade-vote</c>.</summary>
/// <param name="Grade">What it felt like: a Font or V grade.</param>
/// <param name="SetGradeSeen">The set grade the person saw, null for none; another one by now is a 409.</param>
/// <param name="Lap">The graded number of laps; 1 when left out.</param>
public sealed record DeviceGradeVoteRequest(string? Grade, string? SetGradeSeen, int Lap = 1);
