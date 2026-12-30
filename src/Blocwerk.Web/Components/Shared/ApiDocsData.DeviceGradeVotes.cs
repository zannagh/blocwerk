// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's grade votes, for the reference.</summary>
internal static partial class ApiDocsData
{
    private const string GradeVoteAnswer =
        "{\n  \"laps\": [ { \"lap\": 1, \"setGrade\": \"6B+\", \"setLabel\": \"6B+\", \"disputed\": true,"
        + "\n    \"votes\": [ { \"grade\": \"6C\", \"label\": \"6C\", \"count\": 2 } ], \"leading\": { \"grade\": \"6C\", \"label\": \"6C\" },"
        + "\n    \"mine\": { \"grade\": \"6C\", \"label\": \"6C\" }, \"below\": { \"grade\": \"6B\", \"label\": \"6B\" }, \"above\": { \"grade\": \"6C\", \"label\": \"6C\" },"
        + "\n    \"canVote\": true, \"canDecide\": false, \"levels\": null } ]\n}";

    private static ApiEndpointDoc[] DeviceGradeVoteEndpoints =>
    [
        new("GET", "/api/v1/walls/{wallId}/boulders/{boulderId}/grade-vote", "What climbers say about the grade, your own vote and what you may do.",
            [WallParam, BoulderParam], null, GradeVoteAnswer, "Device key only; members of the wall. One block per graded number of laps. No names."),
        new("PUT", "/api/v1/walls/{wallId}/boulders/{boulderId}/grade-vote", "Say what the boulder felt like.",
            [WallParam, BoulderParam], "{\n  \"grade\": \"6C\",\n  \"setGradeSeen\": \"6B+\",\n  \"lap\": 1\n}", GradeVoteAnswer,
            "Device key only; who has a log of that number of laps and did not set the boulder (403). Another set grade by now than setGradeSeen is a 409. In a gym with grades of its own, on /api/v1/gyms/{gymId}/boulders/{boulderId}/grade-vote, levelId says one of its levels and grade is left out."),
        new("DELETE", "/api/v1/walls/{wallId}/boulders/{boulderId}/grade-vote", "Take your vote back.",
            [WallParam, BoulderParam, new("lap", "query", "The graded number of laps; 1 when left out.")], null, GradeVoteAnswer, "Device key only."),
        new("POST", "/api/v1/walls/{wallId}/boulders/{boulderId}/grade-vote/decide", "Keep the set grade, or move it.",
            [WallParam, BoulderParam],
            "{\n  \"action\": \"move\",\n  \"grade\": \"6C\",\n  \"setGradeSeen\": \"6B+\",\n  \"votesSeen\": [ { \"grade\": \"6C\", \"count\": 2 } ],\n  \"lap\": 1\n}",
            GradeVoteAnswer,
            DecideNotes + " action is keep or move. If the grade or the votes changed since you read them, the answer is a 409."),
        new("GET", "/api/v1/walls/{wallId}/grade-disputes", "Which grades of the wall's boulders are disputed, for a mark in lists.",
            [WallParam], null,
            "{\n  \"disputes\": [ { \"boulderId\": \"…\", \"lap\": 1, \"grade\": \"6C\" }, { \"boulderId\": \"…\", \"lap\": 2, \"grade\": null } ]\n}",
            "Device key only; members of the wall, a read-only guest gets an empty list. For walls; a gym's section has /api/v1/gyms/{gymId}/sections/{sectionId}/grade-disputes. grade is what an ascent counts as now, null while that is still the set grade."),
    ];
}
