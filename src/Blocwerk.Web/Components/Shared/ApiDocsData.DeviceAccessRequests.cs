// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>Request Access (ask to join a public wall, and the admins' queue), for the device key reference.</summary>
internal static partial class ApiDocsData
{
    private const string AccessRequestNotes =
        "Device key only. 404 while the server has public walls switched off, and for a wall that is not public now or is the demo. "
        + "The GET routes: 20 calls a minute per address, then 429. The POST routes take the key's write limit.";

    private const string AccessRequestAdminNotes =
        "Device key only; admins of the wall (the owner included): 403 for a member without the role, 404 for anybody else, for the demo and "
        + "while the server has public walls switched off. It also answers for a wall that is private again. "
        + "The GET routes: 20 calls a minute per address, then 429. The POST routes take the key's write limit.";

    private static ApiEndpointDoc[] DeviceAccessRequestEndpoints =>
    [
        new("GET", "/api/v1/walls/{wallId}/access-requests", "Where you stand with a public wall you are not a member of.",
            [WallParam],
            null,
            "{\n  \"phase\": \"canRequest\",\n  \"account\": { \"name\": \"Sam Reed\", \"email\": \"sam@example.org\", \"emailConfirmed\": true }\n}",
            AccessRequestNotes + " phase is canRequest, pending, notAccepted (a decline or a block: the two read the same), alreadyMember or notTakingRequests. account is what the wall's admins would "
            + "see of you; email is null for an account without an address."),
        new("POST", "/api/v1/walls/{wallId}/access-requests", "Ask to join the wall. A second ask while one waits changes nothing.",
            [WallParam],
            "{\n  \"note\": \"I climb here on Sundays.\",\n  \"showsAccount\": true\n}",
            "{\n  \"phase\": \"pending\"\n}",
            AccessRequestNotes + " note is optional, at most 280 characters. Send showsAccount true only after telling the person that the wall's "
            + "admins see their account's name and e-mail address. Without it the admins see the account's name only if it shares "
            + "its info on public walls, otherwise shownName (at most 40 characters), and with neither it is a 400. A prohibited word is a 400. At most 5 new requests a day per account (429), "
            + "50 open per wall (phase notTakingRequests). A declined request can be sent again after 30 days; until then, and after a block "
            + "(until an admin takes it back), the phase is notAccepted. The admins get one notice an hour that says how many asked, with no name."),
        new("GET", "/api/v1/walls/{wallId}/access-requests/pending", "The wall's pending requests, oldest first.",
            [WallParam],
            null,
            "[\n  { \"id\": \"<guid>\", \"name\": \"Sam\", \"nameIsTheirOwnChoice\": false, \"email\": \"sam@example.org\", \"emailConfirmed\": true, \"accountAgeDays\": 12, \"note\": \"…\", \"createdAt\": \"…\" }\n]",
            AccessRequestAdminNotes + " name is the "
            + "account's own name when the person was told (showsAccount) or it shares its info on public walls. email is only there "
            + "for a person who was told, else null. Never a user id."),
        new("POST", "/api/v1/walls/{wallId}/access-requests/{requestId}/decision", "Approve, decline or decline and block a pending request.",
            [WallParam, new("requestId", "path", "The request.")],
            "{\n  \"action\": \"approve\"\n}",
            "{}",
            AccessRequestAdminNotes + " action is approve (a member), approveAsGuest, decline or declineAndBlock. 409 when the request "
            + "was decided already: a request decides once. The requester is told nothing of a decline except \"not accepted\"."),
        new("GET", "/api/v1/walls/{wallId}/access-requests/blocked", "The accounts that may not ask this wall again, last blocked first.",
            [WallParam],
            null,
            "[\n  { \"id\": \"<guid>\", \"name\": \"Sam\", \"accountAgeDays\": 12, \"blockedAt\": \"…\" }\n]",
            AccessRequestAdminNotes + " id is the blocked request, never the account."),
        new("POST", "/api/v1/walls/{wallId}/access-requests/{requestId}/unblock", "Take a block back, so the account may ask again at once.",
            [WallParam, new("requestId", "path", "The blocked request.")],
            null,
            "{}",
            AccessRequestAdminNotes + " No error when it is not blocked any more."),
    ];
}
