// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>Public gyms (list, duplicate check, add, change, maintainers, walls), for the device key reference.</summary>
internal static partial class ApiDocsData
{
    private const string GymNotes =
        "Device key only. Reads take the key's sync limit, writes its write limit. A refusal is { message }: 400 for a bad body, "
        + "403 without the role, 404 for a gym that does not exist or is hidden.";

    private const string GymJson =
        "{\n  \"id\": \"<guid>\", \"name\": \"Blockhaus\", \"kind\": \"Gym\", \"address\": \"Musterstr. 1, Freiburg\",\n"
        + "  \"latitude\": null, \"longitude\": null, \"externalGymId\": null, \"isHidden\": false, \"isOwner\": true, \"myRole\": \"Admin\"\n}";

    private static ApiParamDoc GymParam => new("gymId", "path", "A gym.");

    private static ApiEndpointDoc[] DeviceGymEndpoints =>
    [
        new("GET", "/api/v1/gyms", "The gyms, by name, in pages.",
            [new("page", "query", "Zero-based page, 0 to 19."), new("limit", "query", "Gyms a page, 1 to 50 (default 20).")],
            null,
            "{\n  \"gyms\": [ " + "{ … }" + " ],\n  \"nextPage\": 1\n}",
            GymNotes + " nextPage is null on the last page. Hidden gyms are never listed."),
        new("GET", "/api/v1/gyms/search", "The duplicate check before adding a gym: gyms with a similar name in the same town.",
            [new("name", "query", "Part of the name, two characters or more."), new("town", "query", "Optional: part of the address.")],
            null,
            "[ " + "{ … }" + " ]",
            GymNotes + " At most 50, by name; case is ignored. A shorter name answers an empty list."),
        new("GET", "/api/v1/gyms/{gymId}", "One gym.", [GymParam], null, GymJson,
            GymNotes + " myRole is Admin, Moderator or null. A hidden gym is read by its maintainers and app admins only."),
        new("POST", "/api/v1/gyms", "Add a gym. You become its owner and an admin.",
            [],
            "{\n  \"name\": \"Blockhaus\",\n  \"address\": \"Musterstr. 1, Freiburg\",\n  \"latitude\": 47.99,\n  \"longitude\": 7.85\n}",
            GymJson,
            GymNotes + " 201. name (at most 256 characters) and address (at most 512) are required; latitude and longitude only together; "
            + "kind is Gym (Crag is refused for now); externalGymId links a TopLogger gym. The word filter applies. At most 3 new gyms a day "
            + "per account. 403 with code terms_not_accepted before you agreed to the community rules."),
        new("PUT", "/api/v1/gyms/{gymId}", "Change a gym. Its admins only.", [GymParam],
            "{\n  \"name\": \"Blockhaus Freiburg\",\n  \"address\": \"Musterstr. 1, Freiburg\"\n}",
            GymJson,
            GymNotes + " The body is the whole gym, as for POST: a field left out is cleared."),
        new("GET", "/api/v1/gyms/{gymId}/members", "The gym's admins and moderators.", [GymParam], null,
            "[\n  { \"userId\": \"<guid>\", \"name\": \"Sam\", \"role\": \"Admin\", \"isOwner\": true }\n]",
            GymNotes + " For the gym's admins and moderators only. A role in a gym is the same role on each of its walls."),
        new("PUT", "/api/v1/gyms/{gymId}/members/{userId}", "Make a person an admin or a moderator, or change their role. Admins only.",
            [GymParam, new("userId", "path", "The person.")],
            "{\n  \"role\": \"Moderator\"\n}",
            null,
            GymNotes + " 204. The owner's role cannot be changed (400)."),
        new("DELETE", "/api/v1/gyms/{gymId}/members/{userId}", "Take a person's role away. Admins, or the person themselves.",
            [GymParam, new("userId", "path", "The person.")],
            null,
            null,
            GymNotes + " 204. The owner cannot be removed (400)."),
        new("GET", "/api/v1/gyms/{gymId}/walls", "The gym's walls you may read.", [GymParam], null,
            "[\n  { \"id\": \"<guid>\", \"name\": \"Spray wall\", \"photoSha256\": \"<hex>\" }\n]",
            GymNotes + " Every wall for the gym's maintainers; for anybody else the walls they are a member of and, while the server has "
            + "public walls switched on, the others that are not being updated. A gym's wall is public whatever its own setting says."),
    ];
}
