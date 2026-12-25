// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's routes for a wall's own boulder styles and hold types, for the device key reference.</summary>
internal static partial class ApiDocsData
{
    private const string WallCatalogAnswer =
        "{\n  \"entries\": [ { \"flag\": 65536, \"name\": \"Slab\", \"hidden\": false, \"own\": true } ],\n  \"canAdd\": 14\n}";

    private static ApiEndpointDoc[] DeviceWallCatalogEndpoints =>
    [
        .. WallCatalog("boulder-styles", "boulder styles", "style"),
        .. WallCatalog("hold-types", "hold types", "hold type"),
    ];

    private static ApiEndpointDoc[] WallCatalog(string route, string many, string one) =>
    [
        new("GET", $"/api/v1/walls/{{wallId}}/{route}", $"The wall's {many}, for its settings page.",
            [WallParam],
            null,
            WallCatalogAnswer,
            WallAdminNotes + " entries are the built-in ones, then the wall's own, hidden ones included. Only an own one "
                + "can be renamed or hidden, and none is deleted. canAdd is how many more the wall can have."),
        new("POST", $"/api/v1/walls/{{wallId}}/{route}", $"Add a {one} of the wall's own.",
            [WallParam],
            "{\n  \"name\": \"Slab\"\n}",
            WallCatalogAnswer,
            WallAdminNotes + " 400 { message } for a name that is taken or not allowed, and when the wall can have no more. "
                + "A repeat after a lost answer is that 400, never a second one."),
        new("PUT", $"/api/v1/walls/{{wallId}}/{route}/{{flag}}", $"Rename or hide a {one} of the wall's own.",
            [WallParam],
            "{\n  \"name\": \"Slabby\",\n  \"hidden\": true\n}",
            WallCatalogAnswer,
            WallAdminNotes + " flag is the entry's. Only what is sent changes. 400 { message } for a refused name or a "
                + "built-in one, 404 { message } for a flag the wall does not have."),
    ];
}
