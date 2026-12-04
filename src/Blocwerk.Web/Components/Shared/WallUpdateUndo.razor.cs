// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallUndo;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>Code-behind of the "Undo the last update" section, through <see cref="IWallUndoService"/>.</summary>
public partial class WallUpdateUndo
{
    private Guid loadedWallId;
    private bool busy;
    private string? message;
    private string? failure;
    private WallUndoPreview? preview;

    /// <summary>The wall.</summary>
    [Parameter]
    public Guid WallId { get; set; }

    /// <summary>Set behind a share link: never offered there.</summary>
    [Parameter]
    public string? ShareToken { get; set; }

    /// <summary>Raised after an undo, so the page loads the wall again.</summary>
    [Parameter]
    public EventCallback OnUndone { get; set; }

    [Inject]
    private IWallUndoService Undo { get; set; } = default!;

    [Inject]
    private IKioskContext KioskContext { get; set; } = default!;

    [Inject]
    private ILogger<WallUpdateUndo> Logger { get; set; } = default!;

    private bool Hidden => KioskContext.IsKiosk || !string.IsNullOrEmpty(ShareToken);

    protected override async Task OnParametersSetAsync()
    {
        if (WallId == loadedWallId || Hidden)
        {
            return;
        }

        loadedWallId = WallId;
        message = null;
        failure = null;
        await LoadAsync();
    }

    private static string Question(WallUndoPreview p) =>
        p.BouldersKept.Count + p.HoldsLeft.Count + p.HoldsBack.Count + p.LinksLost == 0
            ? "Undo the last update? Everything done since comes along."
            : $"Undo the last update? {PlainCopy.Plural(p.BouldersKept.Count, "boulder")} and the work on "
              + $"{PlainCopy.Plural(p.HoldsLeft.Count, "hold")} listed above stay with the undone version."
              + (p.HoldsBack.Count > 0 ? $" {PlainCopy.Plural(p.HoldsBack.Count, "deleted hold")} will be back." : string.Empty);

    private static string? ModelText(WallUndoModelKind kind) => kind switch
    {
        WallUndoModelKind.Earlier => "The 3D model shows the undone version, so the earlier 3D model is shown again. Holds may need to be placed on it again.",
        WallUndoModelKind.Hidden => "The 3D model shows the undone version and no earlier one is stored, so the 3D view and the close-ups are hidden until there is a new model.",
        _ => null,
    };

    private async Task LoadAsync()
    {
        try
        {
            preview = await Undo.PreviewAsync(WallId);
        }
        catch (UserFacingException ex)
        {
            preview = null;
            failure ??= ex.Message;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            preview = null;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not load what an undo on wall {WallId} would do", WallId);
            preview = null;
        }
    }

    private async Task UndoAsync()
    {
        if (busy || preview is not { } shown)
        {
            return;
        }

        busy = true;
        message = null;
        failure = null;
        try
        {
            await Undo.UndoAsync(WallId, shown.RecordId, shown.Version);
            message = string.Join(" ", new[] { "The update was undone.", ModelText(shown.Model) }.OfType<string>());
            await OnUndone.InvokeAsync();
        }
        catch (UserFacingException ex)
        {
            failure = ex.Message;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not undo the update of wall {WallId}", WallId);
            failure = "The update could not be undone. Nothing was changed, please try again.";
        }
        finally
        {
            busy = false;
            await LoadAsync();
        }
    }
}
