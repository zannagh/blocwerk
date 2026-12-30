// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>Inviting people to help run a gym, for the device key reference.</summary>
internal static partial class ApiDocsData
{
    private const string InvitationTokenJson = "{\n  \"token\": \"<token>\"\n}";

    private static ApiEndpointDoc[] DeviceGymInvitationEndpoints =>
    [
        new("GET", "/api/v1/gyms/{gymId}/invitations", "The unanswered invitations to help run the gym.", [GymParam], null,
            "[\n  { \"id\": \"<guid>\", \"role\": \"Moderator\", \"createdAt\": \"2026-12-20T18:05:00+00:00\", \"expiresAt\": \"2026-12-27T18:05:00+00:00\" }\n]",
            GymNotes + " The gym's admins only. The link itself is answered only when it is made."),
        new("POST", "/api/v1/gyms/{gymId}/invitations", "Make a link that invites one person to help run the gym.", [GymParam],
            "{\n  \"role\": \"Moderator\"\n}",
            "{\n  \"token\": \"<token>\",\n  \"url\": \"https://blocwerk.app/gyms/invitation#<token>\",\n  \"expiresAt\": \"2026-12-27T18:05:00+00:00\"\n}",
            GymNotes + " The gym's admins only. role is Admin or Moderator. It works once, for 7 days, and only while you are an admin there. 400 with 10 open ones."),
        new("DELETE", "/api/v1/gyms/{gymId}/invitations/{invitationId}", "Take an invitation back.",
            [GymParam, new("invitationId", "path", "An invitation of the gym.")], null, null,
            GymNotes + " The gym's admins only. 204, also when it is gone already."),
        new("POST", "/api/v1/gyms/invitations/open", "What an invitation offers you. Changes nothing.", [], InvitationTokenJson,
            "{\n  \"gymId\": \"<guid>\", \"gymName\": \"Blockhaus\", \"gymAddress\": \"Musterstr. 1, Freiburg\", \"role\": \"Moderator\",\n"
            + "  \"expiresAt\": \"2026-12-27T18:05:00+00:00\", \"alreadyHeld\": false\n}",
            "Device key only; per-key write limit. token is what stands behind the # of the link. 404 when the link doesn't work, or not for you."),
        new("POST", "/api/v1/gyms/invitations/accept", "Accept an invitation: you help run the gym from then on.", [], InvitationTokenJson,
            "{\n  \"gymId\": \"<guid>\"\n}",
            "Device key only; per-key write limit. 400 with the reason when the link doesn't work or you help run the gym already, 403 with code terms-not-accepted before you agreed to the community rules."),
    ];
}
