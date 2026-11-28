// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's 3D view routes in the device-key reference.</summary>
internal static partial class ApiDocsData
{
    private static ApiEndpointDoc[] DeviceView3DEndpoints =>
    [
        new("GET", "/api/v1/walls/{wallId}/view3d", "Whether the wall's 3D view opens for you, as the web's 3D page decides.",
            [WallParam],
            null,
            "{\n  \"status\": \"Ok\"\n}",
            "Device key only. Members; 404 otherwise. status is Ok, NoGeometry, InvalidGeometry or UnderMaintenance (the "
                + "admin running the update gets Ok)."),
        new("POST", "/api/v1/walls/{wallId}/view3d/session", "A one-time URL that opens the web's 3D page in your web view, read-only.",
            [WallParam],
            "{\n  \"boulderId\": \"<guid or null>\"\n}",
            "{\n  \"url\": \"https://…/walls/<wallId>/3d?boulder=<id>&vt=<token>\",\n  \"expiresAt\": \"…\"\n}",
            "Device key only; per-key write limit. Members; 404 otherwise and for a boulder of another wall; 409 { message } "
                + "unless the status is Ok; 429 past 10 live sessions. Open the URL within expiresAt (a minute); it works once. "
                + "It sets an HttpOnly, Secure, SameSite=Lax cookie (blocwerk-view3d) that shows this wall's 3D page, "
                + "read-only, for an hour or until the device key is revoked, and counts nowhere else. No Authorization "
                + "header is needed in the web view."),
    ];
}
