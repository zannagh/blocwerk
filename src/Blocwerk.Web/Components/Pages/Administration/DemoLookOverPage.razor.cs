// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Demo;
using Blocwerk.Core.Enums;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Administration;

/// <summary>
/// The app admin's look-over of a demo wall: every copied name with a box for a new name, every copied photo with keep,
/// the panel's earlier photo, or leave out. Saving stores the choices and refreshes the demo.
/// </summary>
public partial class DemoLookOverPage
{
    private DemoLookOverSheet? sheet;
    private List<DemoLookOverRow> rows = [];
    private bool busy;
    private string? message;

    /// <summary>The demo wall.</summary>
    [Parameter]
    public Guid DemoWallId { get; set; }

    private string DemoHref => sheet is null
        ? "/"
        : $"/walls/{sheet.DemoWallId}/shared/{Uri.EscapeDataString(sheet.ShareToken)}";

    /// <inheritdoc />
    protected override Task OnParametersSetAsync() => LoadAsync();

    private static string Label(DemoLookOverItem item) => item.Kind switch
    {
        DemoLookOverKind.WallName => "Wall name",
        DemoLookOverKind.SegmentName => "Segment",
        DemoLookOverKind.StyleName => "Style",
        DemoLookOverKind.HoldTypeName => "Hold type",
        DemoLookOverKind.BoulderName => "Boulder",
        DemoLookOverKind.WallPhoto => "Wall photo",
        _ => item.Place ?? "Panel photo",
    };

    private string PanelPhoto(Guid panelId) =>
        $"/api/walls/{sheet!.DemoWallId}/panels/{panelId}/photo?token={Uri.EscapeDataString(sheet.ShareToken)}&w=480";

    private async Task LoadAsync()
    {
        try
        {
            sheet = await Demos.LookOverAsync(DemoWallId, CancellationToken.None);
            rows = [.. sheet.Items.Select(i => new DemoLookOverRow(i))];
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException)
        {
            Logger.LogWarning(ex, "Demo look-over of {DemoWallId} not shown", DemoWallId);
            sheet = null;
            message = ex.Message;
        }
    }

    private async Task SaveAsync()
    {
        busy = true;
        message = null;
        try
        {
            var edits = rows.Where(r => r.Changed).Select(r => r.Edit()).ToList();
            var done = await Demos.SaveLookOverAsync(DemoWallId, edits, CancellationToken.None);
            await LoadAsync();
            message = $"Saved. The demo is refreshed: {done.Boulders} boulders, {done.Holds} holds.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or UnauthorizedAccessException)
        {
            Logger.LogWarning(ex, "Demo look-over of {DemoWallId} not saved", DemoWallId);
            message = ex.Message;
        }
        finally
        {
            busy = false;
        }
    }
}
