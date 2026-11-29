// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's wall routes (members, link reminder, invite and visitor links, joining) in the device-key reference.</summary>
internal static partial class ApiDocsData
{
    private const string LinkAnswer = "{\n  \"token\": \"<token>\",\n  \"url\": \"https://…/join/<token>\",\n  \"expiresAt\": null\n}";

    private static ApiEndpointDoc[] DeviceWallEndpoints =>
    [
        new("GET", "/api/v1/walls/{wallId}/members", "The wall's members in join order, as the wall page lists them.",
            [WallParam],
            null,
            "[\n  {\n    \"userId\": \"<guid>\",\n    \"name\": \"Sloper Sam\",\n    \"avatarUrl\": null,\n    \"role\": \"Moderator\","
                + "\n    \"isOwner\": false,\n    \"joinedAt\": \"…\",\n    \"isHidden\": false\n  }\n]",
            "Device key only. Members only; anyone else gets 404. role may be Guest (read-only). Admins also get hidden "
                + "accounts, with isHidden true; offer them in no picker."),
        new("GET", "/api/v1/walls/{wallId}/hold-links", "The linked twin holds, and the cross-panel link reminder: live panels, linked pairs, finalized.",
            [WallParam],
            null,
            "{\n  \"panelCount\": 3,\n  \"linkCount\": 1,\n  \"linksFinalized\": false,\n  \"pairs\": [ [ \"<hold id>\", \"<hold id>\" ] ]\n}",
            "Device key only. Members; the three numbers are null for a plain member. Anyone else gets 404."),
        new("POST", "/api/v1/walls/{wallId}/invite-link", "The wall's invite link, made on first use (the Invite button).",
            [WallParam],
            null,
            LinkAnswer,
            "Device key only. Any member; 403 otherwise."),
        new("POST", "/api/v1/walls/{wallId}/invite-link/rotate", "Replace the invite link; the old one stops working.",
            [WallParam],
            null,
            LinkAnswer,
            "Device key only. Wall admins; 403 otherwise."),
        new("POST", "/api/v1/walls/{wallId}/visit-links", "A one-time, read-only visitor link (the Visit button).",
            [WallParam],
            null,
            "{\n  \"token\": \"<token>\",\n  \"url\": \"https://…/visit/<token>\",\n  \"expiresAt\": \"…\"\n}",
            "Device key only. Members; at most 20 an hour (429 after)."),
        new("DELETE", "/api/v1/walls/{wallId}/members/{userId}", "Remove a member and their beta videos here; the invite link is replaced, the share link stays.",
            [WallParam, new("userId", "path", "A member who is not the owner and not you.")],
            null,
            null,
            "Device key only; per-key write limit. Wall admins. 204; 403 for the owner or yourself; 404 for someone not on the wall; 409 when the membership changed at the same moment."),
        new("POST", "/api/v1/walls/{wallId}/leave", "Leave the wall; the invite link is replaced, the share link stays.",
            [WallParam, new("deleteBetaVideos", "query", "Optional, default true: also delete the beta videos you uploaded to this wall.")],
            null,
            null,
            "Device key only; per-key write limit. Any member but the owner (403); 409 when the membership changed at the same moment. Your favourites and projects here go; ticks, comments and boulders stay."),
        new("POST", "/api/v1/join/{token}", "Join the wall an invite token belongs to, as a member.",
            [new("token", "path", "The token of an invite link.")],
            null,
            "{\n  \"wallId\": \"<guid>\",\n  \"name\": \"The Attic\"\n}",
            "Device key only. Joining again is a no-op; 404 for an unknown or replaced token."),
    ];
}
