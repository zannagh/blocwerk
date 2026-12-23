// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's read-only wall cards (activity, leaderboard, temperature, look-over) and its reads of an earlier generation, for the reference.</summary>
internal static partial class ApiDocsData
{
    private const string MembersReadNotes = "Device key only; members of the wall (404 for anyone else).";

    private static ApiParamDoc PageParam => new("page", "query", "The page, from 0.");

    private static ApiEndpointDoc[] DeviceWallReadEndpoints =>
    [
        new("GET", "/api/v1/walls/{wallId}/activity", "The wall's activity, newest first, a page at a time.",
            [WallParam, PageParam, new("pageSize", "query", "1 to 50; 20 by default.")],
            null,
            "{\n  \"items\": [ { \"id\": \"<guid>\", \"type\": \"BoulderCreated\", \"userId\": \"<guid>\", \"userName\": \"Alex\","
                + " \"boulderId\": \"<guid>\", \"details\": \"Crimp line\", \"timestamp\": \"…\" } ],\n  \"totalCount\": 42,\n  \"page\": 0,\n  \"pageSize\": 20\n}",
            MembersReadNotes),
        new("GET", "/api/v1/walls/{wallId}/boulders/{boulderId}/activity", "One boulder's activity, newest first (5 a page by default).",
            [WallParam, BoulderParam, PageParam],
            null,
            null,
            MembersReadNotes + " Only your own linked AttemptLogged rows have an attemptId. Older unmatched rows and all other rows have null."
                + " For members, an AttemptLogged row can carry the climb's own day: climbedOn (a picked or legacy day in yyyy-MM-dd, shown as it is)"
                + " or climbedAt (a tap instant, shown in the reader's time zone). Never both; neither when the row's own timestamp already gives the day."
                + " laps is how many laps of a circuit they climbed, or null."),
        new("GET", "/api/v1/walls/{wallId}/leaderboard", "The members' leaderboard: hardest send, score and volume.",
            [WallParam],
            null,
            "[\n  { \"userId\": \"<guid>\", \"name\": \"Alex\", \"hardestSendGrade\": \"7A\", \"hardestSendScore\": 700, \"score\": 640, \"volumeMinutes\": 1200 }\n]",
            MembersReadNotes),
        new("GET", "/api/v1/walls/{wallId}/temperature", "The latest reading and one window's bucket averages.",
            [WallParam, new("range", "query", "24h (default), 7d, 30d, 1y or all.")],
            null,
            "{\n  \"latestCelsius\": 19.5,\n  \"range\": \"24h\",\n  \"bucketSeconds\": 720,\n  \"buckets\": [ { \"bucketStart\": \"…\", \"averageCelsius\": 19.2 } ]\n}",
            MembersReadNotes + " A bucket without readings is absent (a gap)."),
        new("GET", "/api/v1/walls/{wallId}/look-over", "The look-over banner: pending, findings, whether you may do it.",
            [WallParam],
            null,
            "{\n  \"pending\": true,\n  \"openFindings\": 3,\n  \"canLookOver\": true\n}",
            MembersReadNotes),
        new("GET", "/api/v1/walls/{wallId}/boulders/{boulderId}/then", "A boulder's holds at an earlier generation of the wall: its \"Then\" view.",
            [WallParam, BoulderParam, new("generation", "query", "Optional: the generation to map onto. Left out: the one the web's Then view shows.")],
            null,
            "{\n  \"generation\": 2,\n  \"holds\": [ { \"id\": \"<guid>\", \"panelId\": \"<guid>\", \"generation\": 2, \"x\": 0.4, \"y\": 0.3, \"radius\": 0.02 } ],"
                + "\n  \"boulderHolds\": [ { \"holdId\": \"<guid>\", \"type\": \"Start\", \"usage\": \"HandAndFoot\" } ],\n  \"missingHolds\": 0\n}",
            MembersReadNotes + " holds are spelled as in the holds document. generation is null (and the lists empty) for a boulder "
                + "with no older state, or when none of its holds maps to that generation. 404 for a generation the wall never had."),
        new("GET", "/api/v1/walls/{wallId}/generations/{generation}/panels", "The wall's panels as they were at a generation.",
            [WallParam, new("generation", "path", "A generation of the wall, from 0 to today's.")],
            null,
            "{\n  \"generation\": 2,\n  \"panels\": [ { \"id\": \"<guid>\", \"col\": 0, \"row\": 0, \"generation\": 2, \"sha\": \"<sha256>\", \"type\": \"image/jpeg\" } ]\n}",
            MembersReadNotes + " Per grid cell the newest promoted panel at or below the generation; read its photo as /api/walls/{wallId}/a/{sha}."),
    ];
}
