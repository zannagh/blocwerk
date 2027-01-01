// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Shared.Ui.Inventory;

/// <summary>The hold inventory list: groups the documents' holds once per new document, then sorts and filters.</summary>
public partial class HoldInventoryList
{
    private readonly Dictionary<Guid, ElementReference> editButtons = [];
    private HoldInventory inventory = HoldInventory.From(null, null);
    private HoldsDocument? groupedHolds;
    private IReadOnlyList<WallDocumentPanel>? groupedPanels;
    private HoldInventorySort sort = HoldInventorySort.MostFirst;
    private string manufacturer = string.Empty;
    private string region = HoldProductText.Regions[0].Value;

    /// <summary>Gets or sets the holds document, or null when there is none.</summary>
    [Parameter]
    public HoldsDocument? Holds { get; set; }

    /// <summary>Gets or sets the wall's live panels (the wall document's).</summary>
    [Parameter]
    public IReadOnlyList<WallDocumentPanel>? Panels { get; set; }

    /// <summary>Gets or sets the share link the page was opened by, if it was: a wall's own picture needs it.</summary>
    [Parameter]
    public string? ShareToken { get; set; }

    /// <summary>
    /// Gets or sets where a wall editor sets products (the wall page, whose Edit opens the editor); null for a viewer who
    /// may not edit holds, who gets no link.
    /// </summary>
    [Parameter]
    public string? EditorHref { get; set; }

    /// <summary>Gets or sets what Edit on a product does; left unset for a viewer who may not edit, who gets no button.</summary>
    [Parameter]
    public EventCallback<Guid> OnEdit { get; set; }

    /// <summary>Gets or sets what a product's 3D button does; left unset where no viewer can be opened.</summary>
    [Parameter]
    public EventCallback<HoldShapeRef> OnShowShape { get; set; }

    /// <summary>Puts the focus back on a product's Edit button, without scrolling there.</summary>
    /// <param name="productId">The product.</param>
    /// <returns>A task.</returns>
    public async Task FocusEditAsync(Guid productId)
    {
        if (editButtons.TryGetValue(productId, out var button))
        {
            try
            {
                await button.FocusAsync(preventScroll: true);
            }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException)
            {
                // The button went away meanwhile: focus is a nicety, and a throw here would end the session.
            }
        }
    }

    /// <summary>"1 hold", "12 holds".</summary>
    /// <param name="count">The number.</param>
    /// <returns>The text.</returns>
    internal static string HoldCountText(int count) => Count(count, "hold");

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        if (ReferenceEquals(Holds, groupedHolds) && ReferenceEquals(Panels, groupedPanels))
        {
            return;
        }

        groupedHolds = Holds;
        groupedPanels = Panels;
        inventory = HoldInventory.From(Holds, Panels);
        if (!inventory.Manufacturers.Contains(manufacturer, StringComparer.OrdinalIgnoreCase))
        {
            manufacturer = string.Empty;
        }
    }

    private static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";
}
