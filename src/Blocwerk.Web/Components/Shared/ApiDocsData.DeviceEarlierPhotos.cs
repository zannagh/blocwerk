// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's routes for the photos a wall no longer shows, for the device key reference.</summary>
internal static partial class ApiDocsData
{
    private static ApiEndpointDoc[] DeviceEarlierPhotoEndpoints =>
    [
        new("GET", "/api/v1/walls/{wallId}/earlier-photos", "The photos the wall no longer shows, newest first, the removed ones included.",
            [WallParam],
            null,
            "[\n  { \"kind\": \"panel\", \"id\": \"<guid>\", \"position\": \"Centre panel\", \"replacedBy\": 3, \"until\": \"…\", \"sha\": \"<hex>\","
                + "\n    \"removedAt\": null, \"removedBy\": null, \"isTodays\": false, \"endsUndoOf\": null }\n]",
            WallAdminNotes + " isTodays: the same picture is on the wall today, so it cannot be removed. endsUndoOf is the time until which "
                + "the last update can be undone, when removing the photo ends that."),
        new("DELETE", "/api/v1/walls/{wallId}/earlier-photos/{kind}/{id}", "Remove one of them for good, with every copy on the server.",
            [WallParam, new("kind", "path", "panel or reset, as listed."), new("id", "path", "The photo's id, as listed.")],
            null,
            "{\n  \"scanOriginalStays\": false\n}",
            WallAdminNotes + " A plain grey picture takes its place; holds and boulders stay. It cannot be undone. No error when it is removed "
                + "already. 400 { message } for a photo the wall shows today, and while an update or a capture of the wall is not finished. "
                + "scanOriginalStays true: the photo came with an iPhone scan, and one of the scan's own photos may still show it; null when it was removed before."),
    ];
}
