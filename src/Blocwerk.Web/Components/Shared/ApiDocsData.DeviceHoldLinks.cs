// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's cross-panel link tool and linked-hold winner routes in the device-key reference.</summary>
internal static partial class ApiDocsData
{
    private const string HoldLinkNotes =
        "Device key only; per-key write limit. The hold editors (owner, admins, moderators); members and guests 403, anyone else 404. "
        + "Answers the wall's links as GET …/hold-links does for an editor.";

    private const string HoldLinksAnswer =
        "{\n  \"panelCount\": 2,\n  \"linkCount\": 1,\n  \"linksFinalized\": false,\n  \"pairs\": [ [ \"<hold id>\", \"<hold id>\" ] ]\n}";

    private const string WinnerAnswer =
        "{\n  \"panels\": [ { \"col\": 0, \"row\": 0, \"number\": 1 }, { \"col\": 1, \"row\": 0, \"number\": 2 } ],"
        + "\n  \"chosen\": null,\n  \"default\": { \"col\": 0, \"row\": 0 },\n  \"isStored\": false\n}";

    private const string SuggestionNotes =
        "Device key only. Wall admins; moderators and members 403, anyone else 404. Answers the suggestions still pending, "
        + "closest first; empty without a 3D model. A write answers 204 when it was done but the list could not be read after it, "
        + "and 400 for a body without two different holds.";

    private const string SuggestionsAnswer =
        "{\n  \"suggestions\": [ {\n    \"a\": { \"holdId\": \"<guid>\", \"panelId\": \"<guid>\", \"panelName\": \"Left panel\", "
        + "\"x\": 0.91, \"y\": 0.4, \"radius\": 0.01, \"color\": \"red\" },\n    \"b\": { … },\n    \"distanceMm\": 12.5\n  } ]\n}";

    private static ApiEndpointDoc[] DeviceHoldLinkEndpoints =>
    [
        new("POST", "/api/v1/walls/{wallId}/hold-links", "Link a hold of one panel with a hold of another as the same physical hold.",
            [WallParam],
            "{\n  \"holdAId\": \"<hold id>\",\n  \"holdBId\": \"<hold id>\"\n}",
            HoldLinksAnswer,
            HoldLinkNotes + " A pair linked already changes nothing. 400 { message } for a hold linked to itself, a hold not on "
                + "this wall or two holds of one panel; 409 { message } when either hold already has a link to the other one's panel."),
        new("DELETE", "/api/v1/walls/{wallId}/hold-links/{holdAId}/{holdBId}", "Break the link between two holds, either order.",
            [WallParam, new("holdAId", "path", "One hold of the link."), new("holdBId", "path", "The other hold of the link.")],
            null,
            HoldLinksAnswer,
            HoldLinkNotes + " No such link is done already."),
        new("PUT", "/api/v1/walls/{wallId}/hold-links/finalized", "Finalize links (hide the reminder until the next wall update), or show it again.",
            [WallParam],
            "{\n  \"finalized\": true\n}",
            HoldLinksAnswer,
            HoldLinkNotes + " Absolute: a retry sets the same state. Any link change by the wall update or a new panel photo shows the reminder again."),
        new("GET", "/api/v1/walls/{wallId}/linked-hold-winner", "The wall setting \"Panel that wins for linked holds\", with the live panels.",
            [WallParam],
            null,
            WinnerAnswer,
            "Device key only; sync limit. Wall admins; moderators and members 403, anyone else 404. chosen is null while the default "
                + "(the centre panel) wins; isStored says whether a choice is stored at all, even one no live panel is at any more."),
        new("PUT", "/api/v1/walls/{wallId}/linked-hold-winner", "Choose the panel that wins for linked holds; null goes back to the default.",
            [WallParam],
            "{\n  \"panel\": { \"col\": 1, \"row\": 0 }\n}",
            WinnerAnswer,
            "Device key only; per-key write limit. Wall admins. Changes no hold: it applies the next time linked holds are brought "
                + "in line. 400 { message } for a cell no live panel is at."),
        new("GET", "/api/v1/walls/{wallId}/hold-link-suggestions", "Holds of two photos on the same spot of the 3D model that are not linked.",
            [WallParam],
            null,
            SuggestionsAnswer,
            SuggestionNotes + " Sync limit."),
        new("POST", "/api/v1/walls/{wallId}/hold-link-suggestions/link", "Link a suggested pair as one physical hold (the hint's Link).",
            [WallParam],
            "{\n  \"holdAId\": \"<hold id>\",\n  \"holdBId\": \"<hold id>\"\n}",
            SuggestionsAnswer,
            SuggestionNotes + " Per-key write limit. 409 { message } when the suggestion is out of date or a hold got another link meanwhile."),
        new("POST", "/api/v1/walls/{wallId}/hold-link-suggestions/reject", "Not the same: the pair is not suggested again.",
            [WallParam],
            "{\n  \"holdAId\": \"<hold id>\",\n  \"holdBId\": \"<hold id>\"\n}",
            SuggestionsAnswer,
            SuggestionNotes + " Per-key write limit. 409 { message } when the holds are no longer on the wall."),
    ];
}
