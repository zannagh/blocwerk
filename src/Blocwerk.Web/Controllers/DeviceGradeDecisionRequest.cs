// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>POST …/grade-vote/decide</c>.</summary>
/// <param name="Action"><c>keep</c> or <c>move</c>.</param>
/// <param name="Grade">The new grade; only with <c>move</c>.</param>
/// <param name="SetGradeSeen">The set grade the person saw, null for none.</param>
/// <param name="VotesSeen">The votes they saw; required. A change since then is a 409.</param>
/// <param name="Lap">The graded number of laps; 1 when left out.</param>
public sealed record DeviceGradeDecisionRequest(
    string? Action,
    string? Grade,
    string? SetGradeSeen,
    IReadOnlyList<DeviceGradeVoteSeen>? VotesSeen,
    int Lap = 1);
