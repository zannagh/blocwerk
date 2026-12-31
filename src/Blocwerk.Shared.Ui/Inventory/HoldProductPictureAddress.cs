// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;

namespace Blocwerk.Shared.Ui.Inventory;

/// <summary>Where the picture a wall shows of a product is read from.</summary>
public static class HoldProductPictureAddress
{
    /// <summary>The shared picture's plain address, the wall's own picture's address, or null for none.</summary>
    public static string? Of(HoldsDocumentProduct product, Guid wallId) => product.WallImageSha switch
    {
        null => null,
        var sha when sha == product.ImageSha => $"/api/hold-products/{product.Id}/image?v={sha}",
        var sha => $"/api/hold-products/{product.Id}/image?wall={wallId}&v={sha}",
    };
}
