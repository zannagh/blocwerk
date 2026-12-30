// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's panel crop and hold tool routes in the device-key reference.</summary>
internal static partial class ApiDocsData
{
    private const string CropNotes =
        "Device key only. Wall admins; members 403, anyone else 404. The rectangle is relative to the photo as shown now (0..1); "
        + "400 for a bad one, 404 { message } for an unknown panel, 409 { message } when the panel cannot be cropped now.";

    private const string HoldToolNotes =
        "Device key only; per-key write limit. The hold editors (owner, admins, moderators); members 403, anyone else 404. "
        + "A tool the service refuses (holds on different photos, a cut that misses, a gone hold) is 400 { message }.";

    private static ApiParamDoc PanelParam => new("panelId", "path", "A live panel photo of the wall.");

    private static ApiEndpointDoc[] DeviceHoldEditingEndpoints =>
    [
        new("GET", "/api/v1/walls/{wallId}/panels/{panelId}/crop", "Whether the panel photo is cropped, to what, and its photo revision.",
            [WallParam, PanelParam],
            null,
            "{\n  \"isCropped\": false,\n  \"crop\": null,\n  \"photoRevision\": 0,\n  \"removedHoldCount\": 0,\n  \"takesTrainingPhotoBack\": false\n}",
            CropNotes + " takesTrainingPhotoBack: saving a crop also takes back the training photo made from this picture; say so before it is saved."),
        new("POST", "/api/v1/walls/{wallId}/panels/{panelId}/crop/preview", "What a crop would cut off: holds and the boulders on them.",
            [WallParam, PanelParam],
            "{\n  \"left\": 0.05,\n  \"top\": 0,\n  \"width\": 0.9,\n  \"height\": 1\n}",
            "{\n  \"removedHoldIds\": [\"<guid>\"],\n  \"keptHoldCount\": 41,\n  \"boulders\": [ { \"id\": \"<guid>\", \"name\": \"Edge\", \"grade\": \"6a\", \"isActive\": true } ]\n}",
            CropNotes),
        new("PUT", "/api/v1/walls/{wallId}/panels/{panelId}/crop", "Crop the panel photo; holds outside are removed once you confirm them.",
            [WallParam, PanelParam],
            "{\n  \"left\": 0.05,\n  \"top\": 0,\n  \"width\": 0.9,\n  \"height\": 1,\n  \"photoRevision\": 0,\n  \"confirmRemovals\": true\n}",
            "{\n  \"applied\": true,\n  \"preview\": { … },\n  \"photoRevision\": 1,\n  \"historicBoulderCount\": 1,\n  \"revertedFromJournal\": false,\n  \"holdsNotRestored\": 0\n}",
            CropNotes + " photoRevision is the GET's photoRevision the rectangle was drawn on; when the photo changed since, 409 and "
                + "nothing is written. Without confirmRemovals a crop that cuts off holds writes nothing and answers applied: false with the preview."),
        new("DELETE", "/api/v1/walls/{wallId}/panels/{panelId}/crop", "Undo the crop: the original photo, with the holds mapped back.",
            [WallParam, PanelParam],
            null,
            "{\n  \"applied\": true,\n  …\n}",
            CropNotes),
        new("POST", "/api/v1/walls/{wallId}/holds/merge/preview", "What merging two holds would look like, and which should stay.",
            [WallParam],
            "{\n  \"firstId\": \"<guid>\",\n  \"secondId\": \"<guid>\"\n}",
            "{\n  \"suggestedKeptId\": \"<guid>\",\n  \"outline\": { … },\n  \"bridged\": false,\n  \"boulders\": { \"<holdId>\": 2 },\n  \"bouldersOnBoth\": 0\n}",
            HoldToolNotes),
        new("POST", "/api/v1/walls/{wallId}/holds/merge", "Merge secondId into firstId (the hold that stays).",
            [WallParam],
            "{\n  \"firstId\": \"<guid>\",\n  \"secondId\": \"<guid>\"\n}",
            "{\n  \"batchId\": \"<guid>\",\n  \"keptHoldId\": \"<guid>\",\n  \"otherHoldId\": \"<guid>\",\n  \"movedBoulders\": 1,\n  \"flaggedForReview\": 0\n}",
            HoldToolNotes),
        new("POST", "/api/v1/walls/{wallId}/holds/{holdId}/split/preview", "What cutting the hold along a stroke would do.",
            [WallParam, new("holdId", "path", "A live hold of the wall.")],
            "{\n  \"stroke\": [ { \"x\": 0.41, \"y\": 0.30 }, { \"x\": 0.44, \"y\": 0.36 } ]\n}",
            "{\n  \"refusal\": null,\n  \"larger\": { … },\n  \"smaller\": { … },\n  \"boulders\": [ { \"id\": \"<guid>\", \"name\": \"Arete\", \"isHistoric\": false } ],\n  \"panelLinks\": 0\n}",
            HoldToolNotes + " A cut that does not work says why in refusal."),
        new("POST", "/api/v1/walls/{wallId}/holds/{holdId}/split", "Cut the hold in two along the stroke.",
            [WallParam, new("holdId", "path", "A live hold of the wall.")],
            "{\n  \"stroke\": [ … ],\n  \"bouldersOnSmallerPart\": [\"<guid>\"],\n  \"panelLinksToSmaller\": null\n}",
            "{\n  \"batchId\": \"<guid>\",\n  \"keptHoldId\": \"<guid>\",\n  \"otherHoldId\": \"<guid>\",\n  \"movedBoulders\": 1,\n  \"flaggedForReview\": 0\n}",
            HoldToolNotes),
        new("POST", "/api/v1/walls/{wallId}/holds/tools/{batchId}/undo", "Undo a merge or split by the batchId it answered.",
            [WallParam, new("batchId", "path", "A merge's or split's batchId.")],
            null,
            null,
            HoldToolNotes),
    ];
}
