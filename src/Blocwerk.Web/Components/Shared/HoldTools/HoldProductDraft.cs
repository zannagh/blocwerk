// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.HoldProducts;

namespace Blocwerk.Web.Components.Shared.HoldTools;

/// <summary>
/// The typed name and buy link of the product details. They are taken from the product only when another product is
/// shown: the editor re-renders often, and copying them on every render threw away what was being typed.
/// </summary>
public sealed class HoldProductDraft
{
    private Guid? loadedId;
    private (string Name, string? BuyUrl) loaded = (string.Empty, null);

    /// <summary>The typed name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The typed buy link.</summary>
    public string? BuyUrl { get; set; }

    /// <summary>True when something typed differs from what was loaded.</summary>
    public bool IsDirty => Name != loaded.Name || (BuyUrl ?? string.Empty) != (loaded.BuyUrl ?? string.Empty);

    /// <summary>
    /// Takes <paramref name="product"/>'s values when it is another product than the one loaded: the waiting proposed
    /// change's when there is one (that is what its creator is editing), the live ones otherwise.
    /// </summary>
    /// <param name="product">The product shown.</param>
    public void Load(HoldProductView product)
    {
        if (product.Id == loadedId)
        {
            return;
        }

        var proposal = product.Proposal is { Approval: Core.Enums.HoldApproval.Waiting } p ? p : null;
        (loadedId, Name, BuyUrl) = (product.Id, proposal?.Name ?? product.Name, proposal is null ? product.BuyUrl : proposal.BuyUrl);
        loaded = (Name, BuyUrl);
    }
}
