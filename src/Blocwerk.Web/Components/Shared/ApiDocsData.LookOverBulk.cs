// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The look-over page's group actions over the API, listed with the look-over.</summary>
internal static partial class ApiDocsData
{
    private const string LookOverBulkNote =
        "Acts only on the findingIds you list (the ones you showed) that still qualify; answers { result: { settled, asked }, "
        + "state } with the look-over's state after it. 400 without findingIds. 403 when the key's owner may not look over the wall.";

    private const string LookOverBulkAnswerJson =
        "{\n  \"result\": { \"settled\": 12, \"asked\": 14 },\n  \"state\": { … }\n}";

    private static ApiEndpointDoc[] LookOverBulkEndpoints() =>
    [
        new("POST", LookOverBase + "/settle", "Settle a kind of finding as fine as it is (the page's \"all fine\").",
            RefreshWall,
            "{\n  \"kind\": \"UnsureMatch\",\n  \"findingIds\": [\"<guid>\"],\n  \"onlyWithoutBoulders\": false\n}",
            LookOverBulkAnswerJson,
            "kind: UnsureMatch (same hold), SameSpot (both are there), DiscardedDetection (not a hold) or UnsureLink (the same hold on both photos); onlyWithoutBoulders "
                + "keeps the ones a boulder uses open. " + LookOverBulkNote),
        new("POST", LookOverBase + "/keep-unchanged", "\"Still there\" for the holds the update could not find that look unchanged.",
            RefreshWall,
            "{\n  \"findingIds\": [\"<guid>\"]\n}",
            LookOverBulkAnswerJson,
            "Only holds that look unchanged on the new photo and that no boulder uses. " + LookOverBulkNote),
        new("POST", LookOverBase + "/remove-unused", "Remove the unused holds the update could not find, as one revertable step.",
            RefreshWall,
            "{\n  \"findingIds\": [\"<guid>\"],\n  \"onlyCovered\": true\n}",
            LookOverBulkAnswerJson,
            "Only holds no current boulder uses; onlyCovered: only those under a new hold. " + LookOverBulkNote),
        new("POST", LookOverBase + "/add-detections", "Add the detector's sure detections as holds, as one revertable step.",
            RefreshWall,
            "{\n  \"findingIds\": [\"<guid>\"]\n}",
            LookOverBulkAnswerJson,
            "Only detections the detector was sure of that overlap no live hold and that sit on no printed marker of the new photo. " + LookOverBulkNote),
        new("GET", LookOverBase + "/panel-size?panelId={panelId}", "The pixel size of a panel photo, to judge a tap for \"it is here\".",
            [.. RefreshWall, new ApiParamDoc("panelId", "query", "The photo (a finding's panelId).")],
            null,
            "{\n  \"width\": 4032,\n  \"height\": 3024\n}",
            "404 when the photo does not decode. 403 when the key's owner may not look over the wall."),
    ];
}
