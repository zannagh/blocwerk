// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>A hold product as the editors and pages show it.</summary>
/// <param name="Id">The product.</param>
/// <param name="ManufacturerId">Its manufacturer.</param>
/// <param name="Manufacturer">The manufacturer's name.</param>
/// <param name="Name">The product's name.</param>
/// <param name="BuyUrl">Where to buy it, if known.</param>
/// <param name="ImageSha">The picture's SHA-256 as lower-case hex, or null without one (or not shown to this reader).</param>
/// <param name="Approval">Whether the product is shared (<see cref="HoldApproval"/>).</param>
/// <param name="Proposal">A change its creator proposed, shown only to the creator and app admins; null for none.</param>
public sealed record HoldProductView(
    Guid Id,
    Guid ManufacturerId,
    string Manufacturer,
    string Name,
    string? BuyUrl,
    string? ImageSha,
    HoldApproval Approval = HoldApproval.Approved,
    HoldProductProposalView? Proposal = null)
{
    public HoldMounts Mounts { get; init; }

    /// <summary>The holds of the set in order; empty: not a set.</summary>
    public IReadOnlyList<HoldSetMember> SetMembers { get; init; } = [];

    public IReadOnlyList<HoldPrice> Prices { get; init; } = [];

    /// <summary>The shapes the wall it was read for shows; none without a wall.</summary>
    public IReadOnlyList<Shapes.HoldModelView> Models { get; init; } = [];

    /// <summary>What the wall it was read for changed for itself.</summary>
    public WallProductFields Own { get; init; }

    /// <summary>The wall's own version as read, to send back with a change; null when the wall has none.</summary>
    public WallProductVersion? OwnVersion { get; init; }

    /// <summary>
    /// The picture the wall it was read for shows, or null for none; read it from that wall's address. <see cref="ImageSha"/>
    /// stays what the product's plain address serves.
    /// </summary>
    public string? WallImageSha { get; init; }
}
