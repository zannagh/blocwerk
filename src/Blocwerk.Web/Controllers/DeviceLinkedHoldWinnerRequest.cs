// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Web.Controllers;

// { panel: { col, row } }, or { panel: null } to go back to the default. The property must be sent: a body without it (an
// empty one, a misspelled key) is refused by the binder ([JsonRequired]) and by the route (HasPanel), so it never resets the
// setting by accident.
/// <summary>Body of <c>PUT /api/v1/walls/{wallId}/linked-hold-winner</c>.</summary>
public sealed class DeviceLinkedHoldWinnerRequest
{
    /// <summary>The refusal of a body without <c>panel</c>.</summary>
    public const string Shape = "Send { panel: { col, row } }, or { panel: null } for the default.";

    private readonly DevicePanelCell? panel;

    /// <summary>The cell of a live panel, or null to go back to the default.</summary>
    [JsonRequired]
    public DevicePanelCell? Panel
    {
        get => panel;
        init
        {
            panel = value;
            HasPanel = true;
        }
    }

    /// <summary>Whether the body named <c>panel</c> at all (null included); set only when it is there.</summary>
    [JsonIgnore]
    public bool HasPanel { get; private set; }
}
