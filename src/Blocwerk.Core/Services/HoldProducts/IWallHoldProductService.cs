// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>
/// A wall's own version of a product: whoever may edit the wall changes it, it shows on that wall at once, and app admins
/// are asked to take it over. A kiosk may not edit.
/// </summary>
public interface IWallHoldProductService
{
    /// <summary>
    /// The product as the wall shows it, for anybody who may read the wall (member, share link, its tablet, a public
    /// wall); else null.
    /// </summary>
    Task<HoldProductView?> GetAsync(Guid wallId, Guid productId, string? shareToken = null);

    /// <summary>
    /// Changes the product for the wall. A change that would leave holds without their set name is refused unless
    /// <paramref name="confirmedLosses"/> covers them (<see cref="HoldSetNamesWouldBeLostException"/>).
    /// </summary>
    /// <remarks>
    /// <paramref name="read"/> is the <see cref="HoldProductView.OwnVersion"/> the editor saw: when somebody else changed
    /// the wall's version since, nothing is written.
    /// </remarks>
    Task<HoldProductView> UpdateAsync(Guid wallId, Guid productId, WallProductEdit edit, WallProductVersion? read, int confirmedLosses = 0);

    /// <summary>How many holds of the wall would lose their set name by going back to the shared data.</summary>
    Task<int> CountLossesOfResetAsync(Guid wallId, Guid productId);

    /// <summary>"Back to the shared data": the wall's own version goes. Refused like <see cref="UpdateAsync"/>.</summary>
    Task<HoldProductView> ResetAsync(Guid wallId, Guid productId, WallProductVersion? read, int confirmedLosses = 0);

    /// <summary>
    /// The wall's picture of a product under the address naming its hash, for anybody who may read the wall (member, share
    /// link, its tablet, a public wall); null otherwise, and for a hash the wall no longer shows.
    /// </summary>
    Task<HoldProductPicture?> PictureAsync(Guid wallId, Guid productId, string sha, string? shareToken);

    /// <summary>Links a model to a product (or one hold of its set) for this wall. Returns the product as the wall shows it.</summary>
    Task<HoldProductView> SetModelAsync(Guid wallId, Guid productId, Guid? setMember, byte[] glb, CancellationToken ct = default);

    /// <summary>Takes the wall's own model away; the shared one shows again, if there is one.</summary>
    /// <remarks>
    /// With <paramref name="expectedSha"/> only the wall's shape of that hash goes, and a merged product's old id needs it:
    /// otherwise <see cref="WallProductChangedException"/>, and nothing is removed.
    /// </remarks>
    Task<HoldProductView> RemoveModelAsync(Guid wallId, Guid productId, Guid? setMember, string? expectedSha = null);

    /// <summary>The file of the model this wall shows with that hash, or null for none the reader may have.</summary>
    Task<Shapes.HoldModelFile?> ModelAsync(Guid wallId, Guid productId, string sha, string? shareToken);
}
