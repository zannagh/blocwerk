// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.HoldProducts;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared.HoldTools;

/// <summary>The selected hold's product in the wall editor (see the markup's header).</summary>
public partial class HoldProductPicker
{
    private readonly string manufacturerListId = $"hp-m-{Guid.NewGuid():N}";
    private readonly string productListId = $"hp-p-{Guid.NewGuid():N}";
    private IReadOnlyList<HoldManufacturerView> manufacturers = [];
    private IReadOnlyList<HoldProductView> products = [];
    private HoldProductView? current;
    private Guid? loadedFor;
    private bool canEdit;
    private bool editing;
    private bool detailsOpen;
    private bool busy;
    private string manufacturer = string.Empty;
    private string product = string.Empty;
    private string? error;

    [Inject]
    private IHoldProductService Products { get; set; } = default!;

    /// <summary>The wall whose hold is edited: creating a product needs its hold editor's rights.</summary>
    [Parameter, EditorRequired]
    public Guid WallId { get; set; }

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
        if (loadedFor == ProductId && (current is not null || ProductId is null))
        {
            return;
        }

        loadedFor = ProductId;
        detailsOpen = false;
        current = ProductId is { } id ? await Products.GetAsync(id) : null;
        canEdit = current is not null && await Products.CanEditAsync(current.Id);
    }

    private async Task StartPicking()
    {
        error = null;
        manufacturer = current?.Manufacturer ?? string.Empty;
        product = current?.Name ?? string.Empty;
        manufacturers = await Products.ListManufacturersAsync();
        await OnManufacturerTyped();
        editing = true;
    }

    private async Task OnManufacturerTyped()
    {
        var key = HoldMatchKey.Of(manufacturer);
        products = manufacturers.FirstOrDefault(m => HoldMatchKey.Of(m.Name) == key) is { } m
            ? await Products.ListProductsAsync(m.Id)
            : [];
    }

    private async Task ApplyAsync()
    {
        busy = true;
        error = null;
        try
        {
            var chosen = await Products.EnsureAsync(WallId, manufacturer, product);
            editing = false;
            current = chosen;
            loadedFor = chosen.Id;
            canEdit = await Products.CanEditAsync(chosen.Id);
            await OnChanged.InvokeAsync(chosen.Id);
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException)
        {
            error = ex is UnauthorizedAccessException ? "You can't add products on this wall." : ex.Message;
        }
        finally
        {
            busy = false;
        }
    }

    private void OnDetailsSaved(HoldProductView saved)
    {
        current = saved;
        detailsOpen = false;
    }
}
