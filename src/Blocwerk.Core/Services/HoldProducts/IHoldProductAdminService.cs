// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>
/// The app admins' care of the shared list: renaming manufacturers and merging duplicates. Nothing is deleted: a merged
/// row points at the one it became, holds and products are moved to it, and every wall that shows one of them resyncs.
/// </summary>
public interface IHoldProductAdminService
{
    /// <summary>Pairs of current manufacturers whose names look alike (one key contains the other, or they differ by little).</summary>
    Task<IReadOnlyList<(HoldManufacturerView A, HoldManufacturerView B)>> LikelyDuplicatesAsync();

    /// <summary>
    /// The products waiting for an app admin, new ones and proposed changes to approved ones, oldest first: what is
    /// asked, who asked, and the walls using it.
    /// </summary>
    Task<IReadOnlyList<HoldProductReview>> ApprovalQueueAsync();

    /// <summary>
    /// Approves a waiting product (and its manufacturer, if that waits too), or applies its waiting proposed change: it is
    /// then shared everywhere. <paramref name="reviewed"/> is the <see cref="HoldProductReview.Version"/> the admin looked
    /// at: when the product changed since, nothing is decided and the admin is asked to look again.
    /// </summary>
    Task ApproveAsync(Guid productId, string reviewed);

    /// <summary>
    /// Turns down a waiting product (hidden from everyone but its creator, who can fix it and send it again), or a proposed
    /// change (the approved version stays). Refused like <see cref="ApproveAsync"/> when the product changed since <paramref name="reviewed"/>.
    /// </summary>
    Task RejectAsync(Guid productId, string reviewed);

    /// <summary>Renames a manufacturer; refused when another current one has that name already (merge them instead).</summary>
    Task RenameManufacturerAsync(Guid manufacturerId, string name);

    /// <summary>
    /// Merges <paramref name="fromId"/> into <paramref name="intoId"/>: its products move over, a product whose name the
    /// target already has is merged into the target's one, and the holds follow. Returns how many holds were moved.
    /// </summary>
    /// <remarks>
    /// Refused with <see cref="HoldSetNamesWouldBeLostException"/>, and nothing merged, when more holds would lose their
    /// set name than <paramref name="confirmedLosses"/>; with <see cref="HoldMergeChangedException"/> when
    /// <paramref name="seen"/> (<see cref="ProductMergePreview.Seen"/>) is not what the merge would do now.
    /// </remarks>
    Task<int> MergeManufacturersAsync(Guid fromId, Guid intoId, int confirmedLosses = 0, string? seen = null);

    /// <summary>What <see cref="MergeProductsAsync"/> would drop and move, with these fields taken; writes nothing.</summary>
    Task<ProductMergePreview> PreviewProductMergeAsync(Guid fromId, Guid intoId, WallProductFields takeFromMerged = WallProductFields.None);

    /// <summary>The same for <see cref="MergeManufacturersAsync"/>.</summary>
    Task<ProductMergePreview> PreviewManufacturerMergeAsync(Guid fromId, Guid intoId);

    /// <summary>The fields both products say something different about: the admin picks which to keep.</summary>
    Task<WallProductFields> MergeDifferencesAsync(Guid fromId, Guid intoId);

    /// <summary>
    /// Merges one product into another (also across manufacturers), walls' own versions included. The kept product's
    /// values stay, except those in <paramref name="takeFromMerged"/>. Returns how many holds were moved; refused like
    /// <see cref="MergeManufacturersAsync"/> when set names would be lost.
    /// </summary>
    Task<int> MergeProductsAsync(
        Guid fromId, Guid intoId, WallProductFields takeFromMerged = WallProductFields.None, int confirmedLosses = 0, string? seen = null);

    /// <summary>The walls' own changes waiting to be taken over or declined, oldest first.</summary>
    Task<IReadOnlyList<WallProductChange>> WallChangesAsync();

    /// <summary>
    /// Makes a wall's change the shared product; the wall's own fields go. <paramref name="version"/> is the one the admin
    /// looked at. Refused with <see cref="HoldSetNamesWouldBeLostException"/> when holds on other walls would lose their
    /// set name and <paramref name="confirmedLosses"/> is lower.
    /// </summary>
    Task TakeOverAsync(Guid wallId, Guid productId, WallProductVersion version, int confirmedLosses = 0);

    /// <summary>Takes a wall's change out of the queue; it stays on that wall.</summary>
    Task DeclineAsync(Guid wallId, Guid productId, WallProductVersion version);

    /// <summary>Changes a shared product's mount types, set, prices or manufacturer.</summary>
    Task UpdateSharedAsync(Guid productId, SharedProductEdit edit, int confirmedLosses = 0);

    /// <summary>The walls' shapes that wait in the queue of wall changes, the oldest first.</summary>
    Task<IReadOnlyList<Shapes.HoldModelChange>> ModelChangesAsync();

    /// <summary>A wall's shape becomes everybody's.</summary>
    Task TakeOverModelAsync(Guid modelId, int version);

    /// <summary>The shape leaves the queue and stays on its wall.</summary>
    Task DeclineModelAsync(Guid modelId, int version);
}
