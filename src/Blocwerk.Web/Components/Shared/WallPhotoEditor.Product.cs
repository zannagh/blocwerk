// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Web.Components.Shared.HoldProducts;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The selected hold's product (HoldProductPicker): a pending edit of the working copy, saved with the batch.</summary>
public partial class WallPhotoEditor
{
    private void SetSelectedProduct(Hold hold, Guid? productId)
    {
        TakeSnapshot();
        if (hold.HoldProductId != productId)
        {
            (hold.SetMemberId, hold.Mount) = (null, null);
        }

        hold.HoldProductId = productId;
        handChoices.Note(hold, nameof(Hold.HoldProductId));
        _updatedHoldIds.Add(hold.Id);
    }

    private void SetSelectedPlace(Hold hold, Guid? member, HoldMounts? mount)
    {
        TakeSnapshot();
        (hold.SetMemberId, hold.Mount) = (member, mount);
        _updatedHoldIds.Add(hold.Id);
    }

    // The product changed: every hold of it loses what is no longer possible. A hold with unsaved changes (or a new one)
    // is still saved with them; a stored one is only shown as the server has it now.
    private ClearedPlaces CorrectPlaces(HoldProductView product)
    {
        var stale = ProductPlaces.Stale(Holds, product);
        if (stale.Count == 0)
        {
            return default;
        }

        TakeSnapshot();
        var cleared = ProductPlaces.Clear(stale, product);
        StateHasChanged();
        return cleared;
    }

    // The members of the hold's product that other holds of the wall already are.
    private IReadOnlySet<Guid> TakenMembers(Hold hold) => Holds
        .Where(h => h.Id != hold.Id && h.HoldProductId == hold.HoldProductId && h.SetMemberId is not null)
        .Select(h => h.SetMemberId!.Value)
        .ToHashSet();
}
