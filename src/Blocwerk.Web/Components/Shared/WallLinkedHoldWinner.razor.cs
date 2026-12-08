// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>Code-behind of the "Panel that wins for linked holds" wall setting.</summary>
public partial class WallLinkedHoldWinner
{
    private Guid loadedWallId;
    private LinkedHoldWinnerSetting? setting;
    private string selected = string.Empty;
    private bool busy;
    private bool saved;
    private string? failure;

    /// <summary>The wall being administered.</summary>
    [Parameter]
    public Guid WallId { get; set; }

    [Inject]
    private ILinkedHoldWinnerService Winners { get; set; } = default!;

    [Inject]
    private ILogger<WallLinkedHoldWinner> Logger { get; set; } = default!;

    private string DefaultLabel => setting?.Panels.FirstOrDefault(p => (p.Col, p.Row) == setting.Default) is { } panel
        ? $"Default: the centre panel ({Label(panel.Number)})"
        : "Default: the centre panel";

    // Route data is loaded here, not in OnInitializedAsync: WallDetail is retained across enhanced navigation.
    protected override async Task OnParametersSetAsync()
    {
        if (WallId == loadedWallId)
        {
            return;
        }

        loadedWallId = WallId;
        saved = false;
        failure = null;
        await LoadAsync();
    }

    private static string Value((int Col, int Row)? cell) => cell is { } c ? $"{c.Col},{c.Row}" : string.Empty;

    // Named as the wall and boulder pages name panels: "Panel 2/3".
    private string Label(int number) => $"Panel {number}/{setting?.Panels.Count}";

    private Task ClearAsync()
    {
        selected = string.Empty;
        return SaveAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            setting = await Winners.GetAsync(WallId);
            selected = Value(setting.Chosen);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Could not load the linked-hold winner panel of wall {WallId}", WallId);
            setting = null;
            failure = "Could not load this setting.";
        }
    }

    private async Task SaveAsync()
    {
        busy = true;
        saved = false;
        failure = null;
        try
        {
            var panel = setting?.Panels.FirstOrDefault(p => Value((p.Col, p.Row)) == selected);
            await Winners.SetAsync(WallId, panel is null ? null : (panel.Col, panel.Row));
            saved = true;
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Could not save the linked-hold winner panel of wall {WallId}", WallId);
            failure = ex is UserFacingException ? ex.Message : "Could not save this setting. Nothing was changed.";
        }
        finally
        {
            // Reload either way, so the list shows what is actually stored.
            await LoadAsync();
            busy = false;
        }
    }
}
