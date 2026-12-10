// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Web.Controllers;

/// <summary>A panel cell of the wall's grid.</summary>
/// <param name="Col">The grid column.</param>
/// <param name="Row">The grid row.</param>
public sealed record DevicePanelCell(int Col, int Row);

/// <summary>A live panel that can win for linked holds.</summary>
/// <param name="Col">The grid column.</param>
/// <param name="Row">The grid row.</param>
/// <param name="Number">The panel's number as the wall page counts panels (row, then column), from 1.</param>
public sealed record DeviceLinkedHoldPanel(int Col, int Row, int Number);

/// <summary>
/// Answer of <c>GET /api/v1/walls/{wallId}/linked-hold-winner</c>: the "Panel that wins for linked holds" setting, as
/// the wall settings page shows it.
/// </summary>
/// <param name="Panels">The live panels to choose from, by row then column.</param>
/// <param name="Chosen">The stored panel while it is still one of <paramref name="Panels"/>; null means the default.</param>
/// <param name="Default">The panel that wins while none is chosen (the centre one); null without panels.</param>
/// <param name="IsStored">Whether a choice is stored at all, even one that no live panel is at any more.</param>
public sealed record DeviceLinkedHoldWinner(
    IReadOnlyList<DeviceLinkedHoldPanel> Panels, DevicePanelCell? Chosen, DevicePanelCell? Default, bool IsStored)
{
    /// <summary>The service's setting, as the app reads it.</summary>
    public static DeviceLinkedHoldWinner From(LinkedHoldWinnerSetting setting) => new(
        setting.Panels.Select(p => new DeviceLinkedHoldPanel(p.Col, p.Row, p.Number)).ToList(),
        Cell(setting.Chosen),
        Cell(setting.Default),
        setting.IsStored);

    private static DevicePanelCell? Cell((int Col, int Row)? cell) => cell is { } c ? new DevicePanelCell(c.Col, c.Row) : null;
}

/// <summary>Body of <c>PUT /api/v1/walls/{wallId}/linked-hold-winner</c>.</summary>
/// <param name="Panel">The cell of a live panel, or null to go back to the default.</param>
public sealed record DeviceLinkedHoldWinnerRequest(DevicePanelCell? Panel);
