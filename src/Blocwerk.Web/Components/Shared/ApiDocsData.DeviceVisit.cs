// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's visitor link routes in the device-key reference.</summary>
internal static partial class ApiDocsData
{
    private const string VisitNotes =
        "No key needed (a guest has none); limited per address like the feed. state is Invalid, Expired, Used, Open, "
        + "GoToWall or SignedIn, as the web's /visit/{token} page decides it: somebody signed in (a device key) never uses a "
        + "link, a member is sent to the wall (GoToWall) and anybody else told it is for guests (SignedIn). wallName for Open "
        + "and GoToWall; wallId only for GoToWall, as the page names an open link's wall but does not give it away.";

    private static ApiParamDoc VisitTokenParam => new("token", "path", "The token of a /visit/{token} link.");

    private static ApiEndpointDoc[] DeviceVisitEndpoints =>
    [
        new("GET", "/api/v1/visit/{token}", "What a visitor link is, without using it (link previews fetch it).",
            [VisitTokenParam],
            null,
            "{\n  \"state\": \"Open\",\n  \"wallId\": null,\n  \"wallName\": \"The Attic\",\n  \"expiresAt\": \"…\","
                + "\n  \"antiforgery\": { \"header\": \"X-Blocwerk-Antiforgery\", \"token\": \"…\" }\n}",
            VisitNotes + " While the link can be used (Open, Used) the answer carries an antiforgery token and sets its cookie, "
                + "as the landing page's form does: keep the cookie and send the token in that header with start."),
        new("POST", "/api/v1/visit/{token}/start", "Use the link and start the visit: the wall, read-only, until expiresAt.",
            [VisitTokenParam],
            "{\n  \"claim\": \"<guid this device keeps for the link>\"\n}",
            "{\n  \"state\": \"GoToWall\",\n  \"wallId\": \"<guid>\",\n  \"wallName\": \"The Attic\",\n  \"expiresAt\": \"…\"\n}",
            VisitNotes + " Sets the visit cookie (blocwerk-visit, HttpOnly) the browser gets; keep it and send it to view the "
                + "wall. The same claim again gets the same visit; another device gets 409 { state: \"Used\" }, and every other "
                + "state is 409 with the state, decided first: a signed-in app gets 409 SignedIn (or GoToWall), never an antiforgery 400. Then 400 "
                + "without a claim or without the antiforgery token (and its cookie) from GET. 403 from a kiosk tablet."),
    ];
}
