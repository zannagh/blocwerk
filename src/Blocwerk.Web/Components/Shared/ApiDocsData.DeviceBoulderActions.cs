// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's boulder actions (publish, archive, grade proposals, variants), for the reference.</summary>
internal static partial class ApiDocsData
{
    private const string ManageNotes =
        "Device key only; the creator, a setter of the boulder or a wall admin (403 otherwise); 404 for a boulder you cannot see.";

    private const string DecideNotes =
        "Device key only; the boulder's setters, its creator included. A wall admin only when no setter is left on the wall, and only for a grade somebody else voted for (403).";

    private const string ProposalAnswer =
        "{\n  \"proposal\": { \"id\": \"<guid>\", \"proposedGrade\": \"7A\", \"proposedByUserId\": \"00000000-0000-0000-0000-000000000000\", \"proposedByName\": \"A climber\" },"
        + "\n  \"canPropose\": false,\n  \"canResolve\": true\n}";

    private static ApiParamDoc ProposalParam => new("proposalId", "path", "The proposal's id, as read.");

    private static ApiEndpointDoc[] DeviceBoulderActionEndpoints =>
    [
        new("POST", "/api/v1/walls/{wallId}/boulders/{boulderId}/publish", "Publish a draft (a no-op when it is published).",
            [WallParam, BoulderParam], null, null, ManageNotes + " 409 for a draft without holds."),
        new("POST", "/api/v1/walls/{wallId}/boulders/{boulderId}/archive", "Move a historic boulder, or a published one marked for review, into the archive.",
            [WallParam, BoulderParam], null, null, ManageNotes + " 409 for any other boulder."),
        new("POST", "/api/v1/walls/{wallId}/boulders/{boulderId}/unarchive", "Restore a boulder from the archive.",
            [WallParam, BoulderParam], null, null, ManageNotes),
        new("POST", "/api/v1/walls/{wallId}/boulders/{boulderId}/confirm-review", "Sign off a boulder marked for review (\"Confirm, it still works\").",
            [WallParam, BoulderParam], null, "{\n  \"boulderId\": \"<guid>\",\n  \"needsReview\": false\n}",
            ManageNotes + " A boulder not marked answers the same; 409 for a historic or archived boulder (revise it instead)."),
        new("GET", "/api/v1/walls/{wallId}/boulders/{boulderId}/grade-proposal", "The open grade proposal and what you may do about it.",
            [WallParam, BoulderParam], null, ProposalAnswer, "Device key only; members of the wall. For older apps: the grade most people voted for against the set one, see grade-vote."),
        new("POST", "/api/v1/walls/{wallId}/boulders/{boulderId}/grade-proposal", "Vote for a different grade.",
            [WallParam, BoulderParam], "{\n  \"grade\": \"7A\",\n  \"clientRequestId\": \"<guid>\"\n}", ProposalAnswer,
            "Device key only; who has logged the boulder and did not set it (403). clientRequestId is optional; the same one again answers the current state."),
        new("POST", "/api/v1/walls/{wallId}/boulders/{boulderId}/grade-proposal/{proposalId}/accept", "Accept the proposal: the boulder takes its grade.",
            [WallParam, BoulderParam, ProposalParam], "{\n  \"expectedGrade\": \"7A\"\n}", ProposalAnswer,
            DecideNotes + " expectedGrade is the grade you saw; a proposal changed meanwhile is a 409."),
        new("POST", "/api/v1/walls/{wallId}/boulders/{boulderId}/grade-proposal/{proposalId}/reject", "Reject the proposal.",
            [WallParam, BoulderParam, ProposalParam], null, ProposalAnswer,
            DecideNotes + " Anybody else takes their own vote back with it."),
        new("PUT", "/api/v1/walls/{wallId}/boulders/{boulderId}/parent", "Make the boulder a variant of another, or of none (null).",
            [WallParam, BoulderParam], "{\n  \"parentId\": \"<guid>\"\n}", null, ManageNotes + " 400 for a cycle, another wall or a boulder not live."),
        new("PUT", "/api/v1/walls/{wallId}/boulders/{boulderId}/variants", "Set the boulders that are variants of this one.",
            [WallParam, BoulderParam], "{\n  \"variantIds\": [ \"<guid>\" ]\n}", null, ManageNotes + " At most 100 distinct ids."),
        new("GET", "/api/v1/walls/{wallId}/boulder-meta", "Creator and setter ids, beta clips, review state, moved holds and your edit right, per boulder.",
            [WallParam],
            null,
            "[\n  { \"boulderId\": \"<guid>\", \"createdByUserId\": \"<guid>\", \"setterIds\": [ \"<guid>\" ], \"hasBetaVideo\": true,"
                + " \"needsReview\": false, \"canEdit\": true, \"movedHolds\": 0, \"canArchive\": false }\n]",
            "Device key only; members of the wall. Not in the boulders document, which share links read too."),
        new("GET", "/api/v1/me/security", "Your sign-in and security set-up, read-only: e-mail, password sign-in, two-factor, linked providers.",
            [],
            null,
            "{\n  \"email\": \"you@example.com\",\n  \"emailVerified\": true,\n  \"hasPassword\": true,\n  \"loginUsername\": \"climber\","
                + "\n  \"totpEnabled\": true,\n  \"recoveryCodesLeft\": 7,"
                + "\n  \"linkedProviders\": [ \"github\" ],\n  \"manageUrl\": \"/profile?tab=account\"\n}",
            "Device key only. Changes stay on the web: a key session may never change account security."),
    ];
}
