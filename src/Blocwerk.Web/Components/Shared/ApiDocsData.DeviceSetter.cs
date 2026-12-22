// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's setter routes (create, variant, revise), for the device key reference.</summary>
internal static partial class ApiDocsData
{
    private const string SetterNotes =
        "Device key only; clientRequestId is required. The web setter's rules: members create, the creator, a setter or a "
        + "wall admin revises (403 otherwise), holds must be on the wall and confirmed, a grade must be a Font or V grade. "
        + "At most 200 distinct holds and 20 distinct setters; a foot colour of at most 32 characters. 404 for a wall you are "
        + "not a member of or a boulder of another wall. The same clientRequestId again returns the boulder as it is now.";

    private const string BoulderAnswer =
        "{\n  \"applied\": true,\n  \"clientRequestId\": \"<guid>\",\n  \"result\": {\n    \"boulderId\": \"<guid>\",\n    \"wallId\": \"<guid>\","
        + "\n    \"name\": \"Crimp line\",\n    \"grade\": \"6B+\",\n    \"isDraft\": false,\n    \"holdCount\": 6\n  }\n}";

    private static ApiEndpointDoc[] DeviceSetterEndpoints =>
    [
        new("POST", "/api/v1/walls/{wallId}/boulders", "Set a boulder on the wall; with variantOfBoulderId, a variant of one.",
            [WallParam],
            "{\n  \"name\": \"Crimp line\",\n  \"grade\": \"6B+\",\n  \"holds\": [ { \"holdId\": \"<guid>\", \"type\": \"Start\", \"usage\": \"HandAndFoot\" } ],"
                + "\n  \"isDraft\": false,\n  \"styles\": 0,\n  \"customRule\": null,\n  \"variantOfBoulderId\": null,\n  \"clientRequestId\": \"<guid>\"\n}",
            BoulderAnswer,
            SetterNotes),
        new("PUT", "/api/v1/walls/{wallId}/boulders/{boulderId}", "Revise a boulder. Every field is optional: one left out keeps its value; \"\" or [] clears.",
            [WallParam, BoulderParam],
            "{\n  \"clientRequestId\": \"<guid>\",\n  \"grade\": \"6C\",\n  \"holdTypes\": [ \"Crimp\" ]\n}",
            BoulderAnswer,
            SetterNotes + " Fields: name, grade, lapGrades, kickboardFootholdsOn, handsFollowFeet, footColorOnly, noMatch, customRule, styles, "
                + "holdTypes, holds (never empty), setters. knownStyles: every style flag your client can switch off; "
                + "stored styles outside it are kept (left out: flags 1 to 256). holdTypes: a wall's own type (wallHoldTypes) as custom-<bit>, e.g. custom-16; "
                + "knownHoldTypes: every hold-type flag your client can switch off; stored types outside it are kept (left out: flags 1 to 64)."),
        new("GET", "/api/v1/walls/{wallId}/boulders/{boulderId}/revise-prefill", "The holds the revise page pre-selects on today's wall.",
            [WallParam, BoulderParam],
            null,
            "{\n  \"holds\": [ { \"holdId\": \"<guid>\", \"type\": \"Start\", \"usage\": \"HandAndFoot\", \"guessed\": false } ],"
                + "\n  \"unmappedCount\": 0,\n  \"splitCount\": 0,\n  \"startPanelId\": \"<guid>\"\n}",
            "Device key only; the creator, a setter or a wall admin (403 for other members). guessed picks need the setter's confirmation."),
    ];
}
