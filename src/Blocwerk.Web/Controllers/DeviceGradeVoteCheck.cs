// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Grades;

namespace Blocwerk.Web.Controllers;

/// <summary>What the grade vote routes of a wall and of a gym's section check in a body before anything is read.</summary>
internal static class DeviceGradeVoteCheck
{
    /// <summary>The message of a 400 for a vote without a grade.</summary>
    public const string GradeMissing = "grade is required.";

    /// <summary>The decision <paramref name="request"/> asks for, or the message of a 400.</summary>
    public static (GradeDecision? Decision, string? Error) Read(DeviceGradeDecisionRequest request)
    {
        var move = request.Action == "move";
        if ((!move && request.Action != "keep") || move == string.IsNullOrWhiteSpace(request.Grade))
        {
            return (null, "action must be keep, or move with a grade.");
        }

        if (request.VotesSeen is not { } seen || seen.Any(v => v?.Grade is null) || seen.DistinctBy(v => v.Grade).Count() != seen.Count)
        {
            return (null, "votesSeen must list each grade once.");
        }

        var shown = new GradeSeen(request.SetGradeSeen, seen.ToDictionary(v => v.Grade, v => v.Count));
        return (new GradeDecision(request.Grade, request.Lap, shown), null);
    }
}
