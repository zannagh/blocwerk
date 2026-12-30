// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The selected hold's product (HoldProductPicker): a pending edit of the working copy, saved with the batch.</summary>
public partial class WallPhotoEditor
{
    private void SetSelectedProduct(Hold hold, Guid? productId)
    {
        TakeSnapshot();
        hold.HoldProductId = productId;
        handChoices.Note(hold, nameof(Hold.HoldProductId));
        _updatedHoldIds.Add(hold.Id);
    }
}
