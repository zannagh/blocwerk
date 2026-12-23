// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>Code-behind of "Start this wall again", through <see cref="IWallScanProcessService"/>.</summary>
public partial class ScanStartAgainSection
{
    private Guid loadedWallId;
    private bool busy;
    private string? failure;
    private ScanStartAgain? offer;

    /// <summary>The wall.</summary>
    [Parameter]
    public Guid WallId { get; set; }

    /// <summary>Set behind a share link: never offered there.</summary>
    [Parameter]
    public string? ShareToken { get; set; }

    /// <summary>Raised after the wall started again, so the page loads it anew.</summary>
    [Parameter]
    public EventCallback OnStartedAgain { get; set; }

    [Inject]
    private IWallScanProcessService Scans { get; set; } = default!;

    [Inject]
    private IKioskContext KioskContext { get; set; } = default!;

    [Inject]
    private ILogger<ScanStartAgainSection> Logger { get; set; } = default!;

    internal static string Question(ScanStartAgain o) =>
        $"Throw this scan away? The wall loses its 3D model, {PlainCopy.Plural(o.Panels, "photo")} and {PlainCopy.Plural(o.Holds, "hold")}. "
        + "Changes you made to its holds are lost too."
        + (o.Angle is { } angle ? $" Its angle is {angle}° again." : string.Empty)
        + " This cannot be undone.";

    protected override async Task OnParametersSetAsync()
    {
        if (WallId == loadedWallId || KioskContext.IsKiosk || !string.IsNullOrEmpty(ShareToken))
        {
            return;
        }

        loadedWallId = WallId;
        failure = null;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            offer = await Scans.GetStartAgainAsync(WallId, CancellationToken.None);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            offer = null;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not read whether wall {WallId} can start again", WallId);
            offer = null;
        }
    }

    private async Task StartAgainAsync()
    {
        if (busy || offer is not { } shown)
        {
            return;
        }

        busy = true;
        failure = null;
        try
        {
            await Scans.StartAgainAsync(WallId, shown.ScanId, CancellationToken.None);
            offer = null;
            await OnStartedAgain.InvokeAsync();
        }
        catch (Exception ex) when (ex is ScanUploadException or UserFacingException)
        {
            failure = ex.Message;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not start wall {WallId} again", WallId);
            failure = "The wall could not be started again. Nothing was changed, please try again.";
        }
        finally
        {
            busy = false;
        }
    }
}
