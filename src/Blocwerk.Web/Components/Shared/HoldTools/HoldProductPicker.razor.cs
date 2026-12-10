// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.HoldProducts;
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
    private bool canEdit;
    private bool busy;
    private string manufacturer = string.Empty;
    private string product = string.Empty;

    [Inject]
    private IHoldProductService Products { get; set; } = default!;

    /// <summary>The wall whose hold is edited: creating a product needs its hold editor's rights.</summary>
    [Parameter, EditorRequired]
    public Guid WallId { get; set; }

    /// <summary>The selected hold: choosing another closes what was open for this one.</summary>
    [Parameter, EditorRequired]
    public Guid HoldId { get; set; }

    /// <summary>The selected hold's product, or null.</summary>
    [Parameter]
    public Guid? ProductId { get; set; }

    /// <summary>The product to set on the hold (a pending edit), or null to clear it.</summary>
    [Parameter]
    public EventCallback<Guid?> OnChanged { get; set; }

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

        current = ProductId is { } id ? await Products.GetAsync(id) : null;
        canEdit = current is not null && await Products.CanEditAsync(current.Id);
    }

    private async Task StartPicking()
    {
        var hold = HoldId;
        session.Error = null;
        manufacturer = current?.Manufacturer ?? string.Empty;
        product = current?.Name ?? string.Empty;
        manufacturers = await Products.ListManufacturersAsync();
        await OnManufacturerTyped();

        // Another hold was selected while the lists loaded: the fields belong to that one now, closed.
        session.Editing = hold == HoldId;
    }

    private async Task OnManufacturerTyped()
    {
        var key = HoldMatchKey.Of(manufacturer);
        products = manufacturers.FirstOrDefault(m => HoldMatchKey.Of(m.Name) == key) is { } m
            ? await Products.ListProductsAsync(m.Id)
            : [];
    }

    private async Task ClearAsync()
    {
        session.Chose(null);
        current = null;
        canEdit = false;
        await OnChanged.InvokeAsync(null);
    }

    private async Task ApplyAsync()
    {
        var hold = HoldId;
        busy = true;
        session.Error = null;
        try
        {
            var chosen = await Products.EnsureAsync(WallId, manufacturer, product);
            if (hold != HoldId)
            {
                // Another hold was selected while the product was saved: it is in the list now, but set on no hold.
                return;
            }

            session.Chose(chosen.Id);
            current = chosen;
            canEdit = await Products.CanEditAsync(chosen.Id);
            await OnChanged.InvokeAsync(chosen.Id);
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException)
        {
            session.Error = ex is UnauthorizedAccessException ? "You can't add products on this wall." : ex.Message;
        }
        finally
        {
            busy = false;
        }
    }

    private void OnDetailsSaved(HoldProductView saved)
    {
        current = saved;
        session.DetailsOpen = false;
    }
}
