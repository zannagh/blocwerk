// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Web.Components.Shared.HoldProducts;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared.HoldTools;

/// <summary>The selected hold's product in the wall editor (see the markup's header).</summary>
public partial class HoldProductPicker
{
    private readonly string idPrefix = $"hp-{Guid.NewGuid():N}";
    private readonly HoldProductPickerSession session = new();
    private IReadOnlyList<HoldManufacturerView> manufacturers = [];
    private IReadOnlyList<HoldProductView> products = [];
    private HoldProductView? current;
    private HoldProductView? shared;
    private ElementReference opener;
    private Blocwerk.Shared.Ui.Inventory.HoldShapeRef? shape;
    private bool focusOpener;
    private string? dropped;
    private bool canEdit;
    private bool busy;
    private int detailsGeneration;
    private string manufacturer = string.Empty;
    private string product = string.Empty;

    [Inject]
    private IHoldProductService Products { get; set; } = default!;

    [Inject]
    private IWallHoldProductService Walls { get; set; } = default!;

    [Inject]
    private ILogger<HoldProductPicker> Logger { get; set; } = default!;

    /// <summary>The wall whose hold is edited: creating a product needs its hold editor's rights.</summary>
    [Parameter, EditorRequired]
    public Guid WallId { get; set; }

    /// <summary>The selected hold: choosing another closes what was open for this one.</summary>
    [Parameter, EditorRequired]
    public Guid HoldId { get; set; }

    /// <summary>The selected hold's product, or null.</summary>
    private HoldProductDetails? details;

    [Parameter]
    public Guid? ProductId { get; set; }

    /// <summary>Which hold of the product's set it is, or null.</summary>
    [Parameter]
    public Guid? SetMemberId { get; set; }

    /// <summary>How it is mounted, or null.</summary>
    [Parameter]
    public HoldMounts? Mount { get; set; }

    /// <summary>The members of the selected product that other holds of the wall are already.</summary>
    [Parameter]
    public IReadOnlySet<Guid> Taken { get; set; } = new HashSet<Guid>();

    /// <summary>Which one and how mounted, to set on the hold (a pending edit).</summary>
    [Parameter]
    public EventCallback<(Guid? Member, HoldMounts? Mount)> OnPlaced { get; set; }

    /// <summary>The product to set on the hold (a pending edit), or null to clear it.</summary>
    [Parameter]
    public EventCallback<Guid?> OnChanged { get; set; }

    /// <summary>Takes from every hold of the product what is no longer possible for it, and says on how many.</summary>
    [Parameter]
    public Func<HoldProductView, ClearedPlaces>? CorrectPlaces { get; set; }

    [Inject]
    private IKioskContext KioskContext { get; set; } = default!;

    private bool CanSendAgain => canEdit && current is { Approval: not Core.Enums.HoldApproval.Approved };

    private string? MatchHint => manufacturers.FirstOrDefault(m =>
        HoldMatchKey.Of(m.Name) == HoldMatchKey.Of(manufacturer) && m.Name != manufacturer.Trim()) is { } m
        ? $"Using {m.Name}."
        : null;

    protected override async Task OnParametersSetAsync()
    {
        if (!session.Follow(HoldId, ProductId))
        {
            return;
        }

        (dropped, shape) = (null, null);
        var generation = session.Generation;
        var shown = ProductId is { } id ? await SeenAsync(id) : null;
        var editable = shown is not null && await Products.CanEditAsync(shown.Id);
        if (session.IsCurrent(generation))
        {
            (current, canEdit) = (shown, editable);
        }
    }

    private Blocwerk.Contracts.Documents.HoldsDocumentProduct Shaped(HoldProductView view) =>
        Blocwerk.Web.Components.Shared.HoldProducts.ShapedProduct.Of(view, WallId);

    // As the wall shows it; the shared one where the wall may not be read (nothing of it is edited then).
    private async Task<HoldProductView?> SeenAsync(Guid id) => await Walls.GetAsync(WallId, id) ?? await Products.GetAsync(id);

    private void OpenDialog()
    {
        detailsGeneration = session.Generation;
        session.DetailsOpen = true;
        dropped = null;
    }

    private async Task CloseDialogAsync(Guid productId, bool saved)
    {
        (session.DetailsOpen, focusOpener) = (false, session.IsCurrent(detailsGeneration));
        if (!saved || await SeenAsync(productId) is not { } seen)
        {
            return;
        }

        // Every hold of that product, whichever is selected by now.
        dropped = CorrectPlaces?.Invoke(seen).Said;
        if (current?.Id == seen.Id)
        {
            current = seen;
        }
    }

    // Only what is drawn is focused: the button that opened the dialog may be gone by now.
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusOpener && !session.DetailsOpen)
        {
            focusOpener = false;
            if (!session.Editing && current is not null && !CanSendAgain && !KioskContext.IsKiosk)
            {
                await SafeFocus.TryAsync(opener);
            }
        }
    }

    private async Task StartPicking()
    {
        var generation = session.Generation;
        session.Error = null;
        manufacturer = current?.Manufacturer ?? string.Empty;
        product = current?.Name ?? string.Empty;
        var makers = await Products.ListManufacturersAsync();
        if (!session.IsCurrent(generation))
        {
            return;
        }

        manufacturers = makers;
        await OnManufacturerTyped();

        // Another hold was selected while the lists loaded: the fields belong to no shown hold, so they stay closed.
        session.Editing = session.IsCurrent(generation);
    }

    private async Task OnManufacturerTyped()
    {
        var generation = session.Generation;
        var key = HoldMatchKey.Of(manufacturer);
        var found = manufacturers.FirstOrDefault(m => HoldMatchKey.Of(m.Name) == key) is { } m
            ? await Products.ListProductsAsync(m.Id)
            : [];
        if (session.IsCurrent(generation))
        {
            products = found;
        }
    }

    private async Task ClearAsync()
    {
        session.DetailsOpen = false;
        session.Chose(null);
        current = null;
        canEdit = false;
        await OnChanged.InvokeAsync(null);
    }

    private async Task ApplyAsync()
    {
        var generation = session.Generation;
        busy = true;
        session.Error = null;
        try
        {
            var chosen = await Products.EnsureAsync(WallId, manufacturer, product);
            var editable = await Products.CanEditAsync(chosen.Id);

            // Another hold was selected while the product was saved: it is in the list now, but set on no hold.
            if (!session.IsCurrent(generation))
            {
                return;
            }

            var seen = await SeenAsync(chosen.Id) ?? chosen;
            if (!session.IsCurrent(generation))
            {
                return;
            }

            session.Chose(chosen.Id);
            (current, canEdit) = (seen, editable);
            await OnChanged.InvokeAsync(chosen.Id);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            session.Error = ex is UnauthorizedAccessException
                ? "You can't add products on this wall."
                : ActionErrorText.Sentence(ex, Logger, "The product could not be added. Try again.");
        }
        finally
        {
            busy = false;
        }
    }

    private async Task OnDetailsSaved(HoldProductView saved)
    {
        // Saved for the hold the details were opened on: when another hold was selected meanwhile, it is not this one's.
        if (!session.IsCurrent(detailsGeneration))
        {
            return;
        }

        session.DetailsOpen = false;
        var seen = await SeenAsync(saved.Id) ?? saved;
        if (session.IsCurrent(detailsGeneration))
        {
            current = seen;
        }
    }

    // The details write the shared product, so they are filled from it: what the wall changed for itself stays its own.
    private async Task LeaveDetailsAsync()
    {
        if (details is null || await details.MayCloseAsync())
        {
            session.DetailsOpen = false;
        }
    }

    private async Task ToggleDetails()
    {
        detailsGeneration = session.Generation;
        session.DetailsOpen = !session.DetailsOpen;
        shared = null;
        if (session.DetailsOpen && current is not null)
        {
            var read = await Products.GetAsync(current.Id);
            if (session.IsCurrent(detailsGeneration))
            {
                shared = read;
            }
        }
    }
}
