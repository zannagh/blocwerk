// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The demo wall route in the device-key reference.</summary>
internal static partial class ApiDocsData
{
    private static ApiEndpointDoc[] DeviceDemoEndpoints =>
    [
        new("GET", "/api/v1/demo", "The server's demo wall, for an app with no account: read it like a share link.",
            [],
            null,
            "{\n  \"wallId\": \"<guid>\",\n  \"name\": \"The Attic · Demo\",\n  \"readToken\": \"<share token>\",\n  \"updatedAt\": \"…\"\n}",
            "No key needed. 404 when the server has no demo (BLOCWERK__DEMOWALLID empty, or that wall not marked as the demo). "
                + "Send readToken as ?token= on the wall's /docs, /d/, /a/, /manifest, /changes and /feed/stream routes, with no "
                + "credential; ask again on each start, as the server may replace it. The token opens no write, and the demo wall "
                + "can't be joined. 30 requests a minute per address, then 429; never cached."),
        new("GET", "/api/v1/public-walls", "The walls anyone may read without an account, by name.",
            [],
            null,
            "{\n  \"walls\": [\n    { \"id\": \"<guid>\", \"name\": \"The Attic\", \"photoSha\": \"<hex or null>\" }\n  ],\n  \"nextPage\": 1\n}",
            "No key needed. ?page= (0 to 19) and ?limit= (1 to 50, default 20); nextPage is null on the last page. No such route (404) "
                + "while the server has public walls switched off. Read a wall with no credential and no token on its /docs, /d/, /a/, "
                + "/changes and /feed/stream routes; the cover photo is /api/walls/{id}/a/{photoSha}. Nothing about people is "
                + "listed. 30 requests a minute per address, then 429; Cache-Control public, no-cache (revalidated on every use)."),
    ];
}
