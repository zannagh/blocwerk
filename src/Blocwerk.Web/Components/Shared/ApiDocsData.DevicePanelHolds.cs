// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's per-panel hold editor routes in the device-key reference.</summary>
internal static partial class ApiDocsData
{
    private const string PanelHoldNotes =
        "Device key only. The hold editors (owner, admins, moderators); members 403, anyone else 404.";

    private static ApiParamDoc EditedPanelParam => new("panelId", "path", "A live panel photo of the wall.");

    private static ApiEndpointDoc[] DevicePanelHoldEndpoints =>
    [
        new("GET", "/api/v1/walls/{wallId}/panels/{panelId}/holds", "The panel photo's live holds, as the hold editor loads them.",
            [WallParam, EditedPanelParam],
            null,
            "[\n  {\n    \"id\": \"<guid>\",\n    \"x\": 0.41,\n    \"y\": 0.62,\n    \"radius\": 0.012,\n    \"shapePoints\": [ { \"dx\": 0.01, \"dy\": 0 }, … ],"
                + "\n    \"color\": \"purple\",\n    \"hasProposedColor\": false,\n    \"category\": \"Hand\",\n    \"material\": null,\n    \"handType\": \"Crimp\","
                + "\n    \"needsReview\": false,\n    \"stackedOnHoldId\": null,\n    \"revision\": 3,\n    \"pull\": { \"dx\": 0, \"dy\": 0.03 },\n    \"productId\": null,\n    \"squeeze\": null,"
                + "\n    \"change\": { \"kind\": \"Moved\", \"text\": \"Moved 6 cm\" },\n    …\n  }\n]",
            PanelHoldNotes + " change: what the last wall update did to the hold (New, Moved, Changed or NotFound) with a line to show, or null. "
                + "proposedPull { dx, dy, certainty }: a pull direction a model suggests, only on a hold without a pull. "
                + "turn (degrees counterclockwise the hold's 3D shape is turned on the photo), forHand (\"Left\", \"Right\" or \"Both\") "
                + "and useWallArrow (the arrow drawn on the wall counts over the shape's) are left out when nobody said. counted "
                + "{ pull, squeeze, forHand, from } is there only when what counts differs from what is stored: it is to show, never to send back."),
        new("POST", "/api/v1/walls/{wallId}/panels/{panelId}/holds/batch", "Save the hold editor's changes: added, updated, marked changed, deleted, in that order.",
            [WallParam, EditedPanelParam],
            "{\n  \"added\": [ { \"clientId\": \"<guid>\", \"x\": 0.2, \"y\": 0.2, \"radius\": 0.02, \"color\": \"blue\", \"category\": \"Foot\", \"stackedOnHoldId\": \"<guid>\" } ],"
                + "\n  \"updated\": [ { \"id\": \"<guid>\", \"x\": 0.55, \"y\": 0.5, \"radius\": 0.03, \"color\": \"red\", \"category\": \"Hand\", \"stackedOnHoldId\": \"<clientId>\" },"
                + "\n    { \"id\": \"<guid>\", \"keepAbsent\": true, \"expectedRevision\": 3, \"color\": null, \"name\": \"Jug\" } ],"
                + "\n  \"markedChanged\": [\"<guid>\"],\n  \"deleted\": [\"<guid>\"]\n}",
            "{\n  \"savedIds\": { \"<clientId>\": \"<guid>\" },\n  \"retired\": [ { \"id\": \"<guid>\", \"name\": \"Edge Problem\" } ],\n  \"holds\": [ … ]\n}",
            PanelHoldNotes + " Per-key write limit. An update carries the hold's whole state, as the web editor sends it: colour, category, "
                + "kickboard, material and hand type are written as sent (null clears); the outline, name and stack are kept when left out "
                + "(resetToCircle, unstack). The pull direction (pull: an arrow's tip relative to the centre, the direction a climber "
                + "pulls on the hold, so a jug's arrow points down), the product (productId) and the squeeze axis of a pinch (squeeze) are kept when left out and cleared by an explicit null. "
                + "To keep a proposedPull send it as pull with pullWasSuggested: true: it is not written when somebody set or removed the direction meanwhile. "
                + "dropProposedPull: true removes it. turn, forHand and useWallArrow are kept when left out; a null turn forgets it, "
                + "and choosing another product or set hold forgets it too. With keepAbsent: true only the fields sent are written: one left out is kept, an explicit "
                + "null clears it (x, y and radius together or not at all, 400 otherwise). With expectedRevision (the hold's revision "
                + "as read), a hold changed since is not overwritten: the rest of the batch is saved and the answer is 409 with "
                + "saved.stale (their ids) and current (their state now); an update that changes nothing (a resend that landed) is "
                + "done. An added hold may name the hold it sits on (stackedOnHoldId: a saved id, or the clientId of another added hold), or "
                + "say with unstack: true that it is on the wall itself; with neither, one that lies on a clearly larger hold is put on it. "
                + "A base on another panel, or added holds in a circle, are 400 with nothing written. "
                + "A move never flags boulders; markedChanged does. Every updated and marked id must be a live hold "
                + "of the panel, checked before anything is written (400), and an id may appear only once per list (400). Boulders "
                + "that lose a deleted hold are retired and listed. The save is one journal batch (api:panel-holds.batch). Its steps "
                + "are separate writes, as on the web: when one fails, the answer has that step's status (403, 404, 400, 409 while "
                + "an earlier send still saves an added hold, or 500 for an unexpected failure) with { message, saved: { savedIds, "
                + "updated, stale, markedChanged, deleted, alreadyGone, retired } }, what stays saved. Resending the same batch is safe even "
                + "when no answer came: every added hold needs a clientId, and a clientId already saved gets its saved id back "
                + "instead of a second hold; a deleted id that no hold has any more counts as done, one that is still another panel's or "
                + "wall's hold is 400 with nothing written. deleted also takes the clientId of a hold this user added on the panel, "
                + "for one whose saved id never arrived; while that add is still being saved the batch is 409 with nothing written."),
    ];
}
