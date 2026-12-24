// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's routes for undoing a wall's last update, for the device key reference.</summary>
internal static partial class ApiDocsData
{
    private static ApiEndpointDoc[] DeviceUpdateUndoEndpoints =>
    [
        new("GET", "/api/v1/walls/{wallId}/update-undo", "Whether the wall's last update can be undone, and what that would do.",
            [WallParam],
            null,
            "{\n  \"offer\": { \"recordId\": \"<guid>\", \"version\": \"…\", \"appliedAt\": \"…\", \"until\": \"…\", \"panels\": 1,"
                + "\n    \"bouldersKept\": [\"Warm-up\"], \"bouldersEdited\": [], \"holdsLeft\": [], \"holdsBack\": [], \"linksLost\": 0,"
                + "\n    \"model\": \"unchanged\" },\n  \"blocked\": null\n}",
            WallAdminNotes + " Both null: nothing to undo. blocked is a sentence why the update cannot be undone (now). An update can be undone for "
                + "14 days. The four lists are names; model is unchanged, earlier or hidden."),
        new("POST", "/api/v1/walls/{wallId}/update-undo", "Undo the last update, as the offer described it.",
            [WallParam],
            "{\n  \"recordId\": \"<guid>\",\n  \"version\": \"…\"\n}",
            null,
            WallAdminNotes + " recordId and version are the offer's. 409 { message } when the wall changed since or the undo is not possible any "
                + "more: read the offer again and ask again."),
    ];
}
