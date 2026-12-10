// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>
/// The app admins' care of the shared list: renaming manufacturers and merging duplicates. Nothing is deleted: a merged
/// row points at the one it became, holds and products are moved to it, and every wall that shows one of them resyncs.
/// </summary>
public interface IHoldProductAdminService
{
    /// <summary>Pairs of current manufacturers whose names look alike (one key contains the other, or they differ by little).</summary>
    Task<IReadOnlyList<(HoldManufacturerView A, HoldManufacturerView B)>> LikelyDuplicatesAsync();

    /// <summary>How many holds (any wall, any generation) are a product of the manufacturer: the holds a merge of it moves.</summary>
    Task<int> CountHoldsOfManufacturerAsync(Guid manufacturerId);

    /// <summary>How many holds (any wall, any generation) are the product: the holds a merge of it moves.</summary>
    Task<int> CountHoldsOfProductAsync(Guid productId);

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
    Task<int> MergeManufacturersAsync(Guid fromId, Guid intoId);

    /// <summary>Merges one product into another (also across manufacturers). Returns how many holds were moved.</summary>
    Task<int> MergeProductsAsync(Guid fromId, Guid intoId);
}
