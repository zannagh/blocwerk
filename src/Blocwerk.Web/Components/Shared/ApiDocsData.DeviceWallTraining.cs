// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's Wall Training routes in the device-key reference.</summary>
internal static partial class ApiDocsData
{
    private const string TrainingNotes =
        "Device key only. The owner's own projects, with the browser's rights: changes only while Wall Training is switched on "
        + "for the account (403 { message } otherwise); another user's project, or one that is gone, 404.";

    private const string TrainingProjectAnswer =
        "{\n  \"id\": \"<guid>\",\n  \"title\": \"Spraywall\",\n  \"state\": \"Draft\",\n  \"detection\": \"Done\",\n  \"imageWidth\": 4032,"
        + "\n  \"imageHeight\": 3024,\n  \"createdAt\": \"…\",\n  \"blurry\": false,\n  \"similar\": [],\n  \"rights\": { \"source\": \"OwnPhoto\", "
        + "\"detail\": null, \"licenceName\": null, \"licenceText\": null, \"authorCredit\": null, \"accepted\": true },"
        + "\n  \"rightsMissing\": null,\n  \"statement\": \"…\",\n  \"openLicences\": [ \"CC0\", \"CC BY\", \"CC BY-SA\" ],\n  \"statementVersion\": 2\n}";

    private static ApiParamDoc TrainingProjectParam => new("projectId", "path", "One of your training projects.");

    private const string TrainingWallNotes =
        "Device key only. The wall's owner only: everybody else, admins of the wall included, 404.";

    private const string TrainingWallAnswer =
        "{\n  \"on\": true,\n  \"since\": \"…\",\n  \"textChanged\": false,\n  \"canSwitchOn\": true,\n  \"photos\": 2,"
        + "\n  \"text\": { \"version\": 1, \"paragraphs\": [ \"…\" ] },\n  \"notice\": null,"
        + "\n  \"facts\": { \"used\": { \"heading\": \"What is used\", \"items\": [ \"…\" ] }, "
        + "\"notUsed\": { \"heading\": \"What is not\", \"items\": [ \"…\" ] }, \"note\": \"…\" }\n}";

    private static ApiEndpointDoc[] DeviceWallTrainingEndpoints =>
    [
        new("GET", "/api/v1/me/wall-training", "Whether you see Wall Training, may add work, your quota and your projects.",
            [],
            null,
            "{\n  \"visible\": true,\n  \"enabled\": true,\n  \"usage\": { \"projects\": 1, \"maxProjects\": 100, \"bytes\": 2400000, \"maxBytes\": 2147483648 },"
                + "\n  \"projects\": [ { \"id\": \"<guid>\", \"title\": \"Spraywall\", \"state\": \"Draft\", \"detection\": \"Done\", \"createdAt\": \"…\", \"storedBytes\": 2400000, "
                + "\"stage\": \"NotUsed\", \"note\": null, \"reason\": \"Blurred\" } ],"
                + "\n  \"notice\": { \"version\": 1, \"title\": \"What your photos are used for\", \"sections\": [ { \"heading\": \"What for\", \"text\": \"…\" } ] }\n}",
            TrainingNotes + " Sync limit. Not visible: usage null and no projects. notice: to be shown and answered before the first upload; null once read."),
        new("POST", "/api/v1/me/wall-training/notice", "The user read what the photos are used for.",
            [],
            "{\n  \"version\": 1\n}",
            "204 No Content",
            TrainingNotes + " Write limit. 400 { message } for another version than the current one: show the new text."),
        new("POST", "/api/v1/me/wall-training/projects", "Upload a photo as a new project (multipart/form-data, the file in photo).",
            [],
            "multipart/form-data: photo",
            "{\n  \"id\": \"<guid>\"\n}",
            TrainingNotes + " Write limit. 400 { message } for the type, size, pixels, a duplicate, the quota or no room for new photos on the server. Detection starts in the background."),
        new("GET", "/api/v1/me/wall-training/projects/{projectId}", "A project's facts, its source statement and what that still lacks.",
            [TrainingProjectParam],
            null,
            TrainingProjectAnswer,
            TrainingNotes + " Sync limit."),
        new("PATCH", "/api/v1/me/wall-training/projects/{projectId}", "Rename a draft project.",
            [TrainingProjectParam],
            "{\n  \"title\": \"Spraywall\"\n}",
            TrainingProjectAnswer,
            TrainingNotes + " Write limit. 409 { message } once it can no longer be changed."),
        new("PUT", "/api/v1/me/wall-training/projects/{projectId}/rights", "Say where the photo comes from.",
            [TrainingProjectParam],
            "{\n  \"source\": \"OpenLicence\",\n  \"detail\": null,\n  \"licenceName\": \"CC BY\",\n  \"licenceText\": \"…\",\n  \"authorCredit\": \"…\",\n  \"accepted\": true\n}",
            TrainingProjectAnswer,
            TrainingNotes + " Write limit. 409 { message } once it can no longer be changed."),
        new("DELETE", "/api/v1/me/wall-training/projects/{projectId}", "Delete the photo and everything labelled on it.",
            [TrainingProjectParam],
            null,
            "204",
            TrainingNotes + " Write limit. Also while switched off."),
        new("GET", "/api/v1/me/wall-training/projects/{projectId}/preview", "The preview JPEG (people already grey).",
            [TrainingProjectParam],
            null,
            "image/jpeg",
            TrainingNotes + " Sync limit."),
        new("GET", "/api/v1/me/wall-training/projects/{projectId}/recognition", "What the detection has found so far, to draw while it runs.",
            [TrainingProjectParam],
            null,
            RecognitionAnswer,
            TrainingNotes + " Sync limit." + RecognitionNotes),
        new("GET", "/api/v1/me/wall-training/projects/{projectId}/versions", "The confirmed versions and the administrator's decisions.",
            [TrainingProjectParam],
            null,
            "[\n  { \"id\": \"<guid>\", \"version\": 1, \"confirmedAt\": \"…\", \"approved\": false, \"rejected\": true, \"withdrawn\": false, \"reason\": \"Blurred\" }\n]",
            TrainingNotes + " Sync limit."),
        new("POST", "/api/v1/me/wall-training/projects/{projectId}/edit-again", "Open a new draft on a confirmed project.",
            [TrainingProjectParam],
            null,
            TrainingProjectAnswer,
            TrainingNotes + " Write limit. 409 { message } when there is nothing confirmed to edit."),
        new("POST", "/api/v1/me/wall-training/projects/{projectId}/withdraw", "Take the photo back for good.",
            [TrainingProjectParam],
            null,
            TrainingProjectAnswer,
            TrainingNotes + " Write limit. Also while switched off."),
        new("GET", "/api/v1/me/wall-training/projects/{projectId}/draft", "The labels as the editor opens them, with the stamp to save against.",
            [TrainingProjectParam],
            null,
            "{\n  \"stamp\": 3,\n  \"detection\": \"Done\",\n  \"detectionError\": null,\n  \"editable\": true,\n  \"canRetry\": false,"
                + "\n  \"unchecked\": [ \"<hold id>\" ],\n  \"wholeImageChecked\": false,\n  \"holds\": [ { \"id\": \"<guid>\", \"x\": 0.3, \"y\": 0.4, "
                + "\"radius\": 0.05, \"shape\": null, \"color\": \"red\", \"category\": \"Hand\", \"material\": null, \"handType\": null, "
                + "\"onKickboard\": false, \"name\": null, \"detected\": true, \"volumeHint\": false, \"saidRight\": false } ],\n  \"areas\": []\n}",
            TrainingNotes + " Sync limit."),
        new("PUT", "/api/v1/me/wall-training/projects/{projectId}/draft", "Save one edit: added, changed and deleted holds.",
            [TrainingProjectParam],
            "{\n  \"stamp\": 3,\n  \"added\": [],\n  \"updated\": [ { … } ],\n  \"deleted\": [ \"<hold id>\" ]\n}",
            "{\n  \"stamp\": 4\n}",
            TrainingNotes + " Write limit. 409 { message } when the labels were saved meanwhile from another page; 400 { message } for a shape "
                + "that cannot be saved. A changed hold keeps its holes and stacking; a changed outline drops its spline points."),
        new("PUT", "/api/v1/me/wall-training/projects/{projectId}/areas", "Replace the areas and the whole-image statement.",
            [TrainingProjectParam],
            "{\n  \"stamp\": 4,\n  \"areas\": [ { \"id\": \"<guid>\", \"kind\": \"Ignore\", \"reason\": \"Person\", \"points\": [ { \"x\": 0.1, \"y\": 0.1 }, … ], "
                + "\"needsCheck\": false } ],\n  \"wholeImageChecked\": false\n}",
            "{\n  \"stamp\": 5\n}",
            TrainingNotes + " Write limit. 409 { message } when saved meanwhile."),
        new("PUT", "/api/v1/me/wall-training/projects/{projectId}/holds/{holdId}/right", "Say that a hold is right as it is, or take that back.",
            [TrainingProjectParam, new("holdId", "path", "One of the draft's holds.")],
            "{\n  \"stamp\": 5,\n  \"right\": true\n}",
            "{\n  \"stamp\": 6,\n  \"unchecked\": [ \"<hold id>\" ]\n}",
            TrainingNotes + " Write limit. The hold counts as checked. 409 { message } when saved meanwhile; 400 { message } for a hold that is gone. "
                + "unchecked null: saved again in the same moment, read the draft."),
        new("POST", "/api/v1/me/wall-training/projects/{projectId}/detect-again", "Detect the holds again after detection failed.",
            [TrainingProjectParam],
            null,
            "204",
            TrainingNotes + " Write limit. 409 { message } when it cannot start again (at most three tries in all)."),
        new("GET", "/api/v1/me/wall-training/projects/{projectId}/confirm-check", "What Confirm would say now.",
            [TrainingProjectParam, new("wholeImageChecked", "query", "Optional: answer as if this were saved. Nothing is saved.")],
            null,
            "{\n  \"blocks\": [],\n  \"warnings\": [ \"…\" ],\n  \"holds\": 41,\n  \"checkedHolds\": 41,\n  \"rejected\": 3,\n  \"canConfirm\": true,\n  \"noRoom\": null\n}",
            TrainingNotes + " Sync limit."),
        new("POST", "/api/v1/me/wall-training/projects/{projectId}/confirm", "Freeze the labels saved at the stamp as the next version.",
            [TrainingProjectParam],
            "{\n  \"stamp\": 5\n}",
            "{\n  \"version\": 1\n}",
            TrainingNotes + " Write limit. 400 { message } with the first reason it is refused (no source, nothing checked, saved meanwhile, the quota)."),
        new("GET", "/api/v1/walls/{wallId}/training", "The wall's switch \"Offer this wall's photos for training\", with the text the owner agrees to.",
            [WallParam],
            null,
            TrainingWallAnswer,
            TrainingWallNotes + " Sync limit. Also 404 while it is off and Wall Training is off for the account. notice: to be read before switching on; null once read."),
        new("PUT", "/api/v1/walls/{wallId}/training", "Agree to the text: switch on, or accept a changed text. Makes no photo.",
            [WallParam],
            "{\n  \"textVersion\": 1\n}",
            TrainingWallAnswer,
            TrainingWallNotes + " Write limit. 409 { message } for another version than the current one: show the new text. 403 { message } while "
                + "Wall Training is off for the account or its notice unread."),
        new("DELETE", "/api/v1/walls/{wallId}/training", "Switch off and take back every training photo made from the wall.",
            [WallParam],
            null,
            "{\n  \"photosTakenBack\": 2\n}",
            TrainingWallNotes + " Write limit. Also while Wall Training is off for the account."),
        new("GET", "/api/v1/walls/{wallId}/training/offer", "The panel photos training photos can be made from now.",
            [WallParam],
            null,
            "{\n  \"generation\": 4,\n  \"panels\": [ { \"panelId\": \"<guid>\", \"col\": 0, \"row\": 0, \"holds\": 41, \"toCheck\": 12, \"projectId\": null } ]\n}",
            TrainingWallNotes + " Sync limit. generation null and no panels when nothing is offered. projectId: the training photo it has already."),
        new("POST", "/api/v1/walls/{wallId}/training/photos", "Make a training photo from each panel photo that has none yet.",
            [WallParam],
            "{\n  \"generation\": 4\n}",
            "{\n  \"made\": [ \"<project id>\" ],\n  \"alreadyThere\": [],\n  \"refused\": [ { \"panelId\": \"<guid>\", \"message\": \"…\" } ]\n}",
            TrainingWallNotes + " Write limit. generation: the offer's. Safe to send again after a lost answer. 409 { message } when the wall was updated "
                + "since, its look-over waits, the switch is off or another upload of yours still runs."),
    ];
}
