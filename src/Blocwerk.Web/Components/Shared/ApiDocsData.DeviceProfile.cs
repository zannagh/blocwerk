// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's profile routes in the device-key reference.</summary>
internal static partial class ApiDocsData
{
    private static ApiEndpointDoc[] DeviceProfileEndpoints =>
    [
        new("GET", "/api/v1/me/profile", "Your identity and the preferences the profile page keeps on your account.",
            [],
            null,
            "{\n  \"id\": \"<guid>\",\n  \"name\": \"Crimp Queen\",\n  \"accountName\": \"octocat\",\n  \"customDisplayName\": \"Crimp Queen\","
                + "\n  \"role\": \"User\",\n  \"memberSince\": \"2026-01-03T10:00:00+00:00\",\n  \"avatarUrl\": \"/api/users/<guid>/avatar\","
                + "\n  \"homeWallId\": null,\n  \"homeGymId\": \"<guid>\",\n  \"gradeScale\": \"font\",\n  \"gymGrades\": \"gym\",\n  \"notifications\": { \"BoulderAdded\": true, \"MemberJoined\": false },"
                + "\n  \"appleLinked\": false\n}",
            "Device key only. appleLinked is true when an Apple ID is linked (POST /api/v1/me/apple)."),
        new("PATCH", "/api/v1/me/profile", "Change the fields you send; null resets the display name or clears the home wall or gym.",
            [],
            "{\n  \"displayName\": \"Crimp Queen\",\n  \"homeWallId\": null,\n  \"gradeScale\": \"v\",\n  \"notifications\": { \"BoulderAdded\": false }\n}",
            null,
            "Device key only; per-key write limit. Answers the whole profile. 400 for an unknown field or value, a name over 256 "
                + "characters or with invisible or text-direction characters, a home "
                + "wall you are not a member of, a gym you can't see, or a wall and a gym at once; a refused body changes nothing."),
        new("GET", "/api/v1/me/public-wall-notice", "The one-time notice that visitors of a public wall can read what you write; 204 when there is none.",
            [],
            null,
            null,
            "Device key only."),
        new("POST", "/api/v1/me/public-wall-notice/seen", "Mark that notice as read, with its asOf. Visitors read comments you write from then on.",
            [],
            null,
            null,
            "Device key only; per-key write limit. 204 either way, 400 without asOf."),
        new("POST", "/api/v1/me/terms", "Agree to the community rules; GET /api/v1/me/account shows termsAcceptedAt (null until you have).",
            [],
            null,
            null,
            "Device key only; per-key write limit. 204, also when you already agreed (the first date stays)."),
        new("GET", "/api/v1/users/{userId}", "Another member's profile: identity and progression, as the web shows it.",
            [
                new("userId", "path", "Someone who shares a wall with you, or you."),
                new("windowDays", "query", "7 to 365, default 90."),
                new("groupBy", "query", "Day, Week (default) or Month."),
            ],
            null,
            "{\n  \"id\": \"<guid>\",\n  \"name\": \"Sloper Sam\",\n  \"role\": \"User\",\n  \"memberSince\": \"…\",\n  \"avatarUrl\": null,"
                + "\n  \"progression\": { \"windowDays\": 90, \"groupBy\": \"Week\", \"buckets\": [ … ] }\n}",
            "Device key only. 404 for anyone you share no wall with, as for an unknown id."),
    ];
}
