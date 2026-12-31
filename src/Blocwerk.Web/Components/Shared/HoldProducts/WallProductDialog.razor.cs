// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.HoldProducts;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared.HoldProducts;

/// <summary>Loads and saves a wall's version of a product (see the markup's header).</summary>
public partial class WallProductDialog
{
    private ProductDraft? draft;
    private (int Holds, Func<int, Task> Again)? losses;
    private string? error;
    private bool busy;
    private bool uploading;
    private ProductForm? form;
    private (Guid Wall, Guid Product)? loaded;

    [Inject]
    private IWallHoldProductService Walls { get; set; } = default!;

    [Inject]
    private ILogger<WallProductDialog> Logger { get; set; } = default!;

    [Parameter, EditorRequired]
    public Guid WallId { get; set; }

    [Parameter, EditorRequired]
    public Guid ProductId { get; set; }

    /// <summary>Closed; true when something was saved.</summary>
    [Parameter]
    public EventCallback<bool> OnClose { get; set; }

    private string? PictureUrl => draft?.Loaded is { WallImageSha: { } sha } view
        ? $"/api/hold-products/{view.Id}/image?wall={WallId}&v={sha}"
        : null;

    protected override async Task OnParametersSetAsync()
    {
        var key = (WallId, ProductId);
        if (loaded == key)
        {
            return;
        }

        loaded = key;
        (draft, losses, error) = (null, null, null);
        var view = await Walls.GetAsync(WallId, ProductId);
        if (loaded != key)
        {
            return;
        }

        if (view is null)
        {
            error = "That product can't be shown.";
        }
        else
        {
            draft = ProductDraft.From(view);
        }
    }

    private Task SaveAsync(int confirmed) => RunAsync(
        () => Walls.UpdateAsync(WallId, ProductId, draft!.ToWallEdit(), draft.Loaded.OwnVersion, confirmed), SaveAsync);

    // Going back to the shared data replaces the form: typed input is asked about first.
    private async Task ResetAsync(int confirmed)
    {
        if (confirmed > 0 || form is null || await form.MayDiscardAsync())
        {
            await RunAsync(() => Walls.ResetAsync(WallId, ProductId, draft!.Loaded.OwnVersion, confirmed), ResetAsync);
        }
    }

    // Escape and a click beside the dialog: not while it saves or uploads, and not over typed input unasked.
    private async Task LeaveAsync()
    {
        if (!busy && !uploading && (form is null || await form.MayDiscardAsync()))
        {
            await OnClose.InvokeAsync(false);
        }
    }

    private async Task RunAsync(Func<Task<HoldProductView>> change, Func<int, Task> again)
    {
        (busy, error, losses) = (true, null, null);
        try
        {
            await change();
            await OnClose.InvokeAsync(true);
        }
        catch (HoldSetNamesWouldBeLostException ex)
        {
            losses = (ex.Holds, again);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            error = ex is UnauthorizedAccessException
                ? "You can't edit products on this wall."
                : ActionErrorText.Sentence(ex, Logger, "The product could not be saved. Try again.");
        }
        finally
        {
            busy = false;
        }
    }
}
