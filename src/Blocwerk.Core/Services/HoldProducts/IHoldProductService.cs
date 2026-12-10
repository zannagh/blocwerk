// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>
/// The shared hold products and manufacturers, for the hold editors. Anyone who may use a wall's hold editor may find or
/// create them and choose them for their holds; a product's name, link and picture are changed only by its creator and app
/// admins (HoldProductRights).
/// A refused name or link is a <see cref="UserFacingException"/>, a refused right an <see cref="UnauthorizedAccessException"/>.
/// </summary>
public interface IHoldProductService
{
    /// <summary>The current manufacturers, by name.</summary>
    Task<IReadOnlyList<HoldManufacturerView>> ListManufacturersAsync();

    /// <summary>The current products of a manufacturer, by name.</summary>
    Task<IReadOnlyList<HoldProductView>> ListProductsAsync(Guid manufacturerId);

    /// <summary>A product, following merges to the one it became; null when there is none.</summary>
    Task<HoldProductView?> GetAsync(Guid productId);

    /// <summary>
    /// The product of these names, made when there is none yet: a name matches by its letters and digits, so "euro holds"
    /// finds "EuroHolds". The caller must be able to edit the holds of <paramref name="wallId"/>.
    /// </summary>
    Task<HoldProductView> EnsureAsync(Guid wallId, string manufacturer, string product);

    /// <summary>Whether the caller may edit the product.</summary>
    Task<bool> CanEditAsync(Guid productId);

    /// <summary>Renames the product and sets its buy link (an absolute http or https address, or null).</summary>
    Task<HoldProductView> UpdateAsync(Guid productId, string name, string? buyUrl);

    /// <summary>
    /// The product's picture (or a proposed change's, with <paramref name="proposed"/>) as the caller may see it, without its
    /// bytes; null when there is none or the caller may not see it (see <see cref="HoldProductViewer"/>).
    /// </summary>
    Task<HoldProductPicture?> PictureAsync(Guid productId, bool proposed);

    /// <summary>The bytes of a picture <see cref="PictureAsync"/> found.</summary>
    Task<byte[]?> PictureBytesAsync(HoldProductPicture picture);

    /// <summary>Stores the product's picture, already scaled by the upload (<see cref="HoldProductImage"/>), or clears it.</summary>
    Task<HoldProductView> SetImageAsync(Guid productId, byte[]? image);
}
