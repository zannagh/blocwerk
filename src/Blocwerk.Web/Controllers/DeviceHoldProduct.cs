// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.HoldProducts;

namespace Blocwerk.Web.Controllers;

/// <summary>A shared hold product, spelled as one of the <c>holds</c> document's <c>products</c>, with three more fields.</summary>
/// <param name="Id">The product.</param>
/// <param name="ManufacturerId">Its manufacturer.</param>
/// <param name="Manufacturer">The manufacturer's name.</param>
/// <param name="Name">The product's name.</param>
/// <param name="BuyUrl">Where to buy it, if known.</param>
/// <param name="ImageSha">The SHA-256, in lower-case hex, of the picture the plain address serves, if it has one.</param>
/// <param name="Approval">Approved, Waiting or Rejected.</param>
/// <param name="Mounts">The ways to mount it, "Screw" and "Bolt"; null when nobody said.</param>
/// <param name="Set">The holds of the set in order; null when it is not a set.</param>
/// <param name="Prices">At most one price per region; null without one.</param>
/// <param name="ChangedForWall">True when the wall asked for shows its own version of some of it.</param>
/// <param name="WallImageSha">The hash of the picture the wall asked for shows.</param>
/// <param name="Models">The 3D shapes the wall asked for shows; empty without one, or without a wall.</param>
public sealed record DeviceHoldProduct(
    Guid Id,
    Guid ManufacturerId,
    string Manufacturer,
    string Name,
    string? BuyUrl,
    string? ImageSha,
    string Approval,
    IReadOnlyList<string>? Mounts = null,
    IReadOnlyList<HoldsDocumentSetHold>? Set = null,
    IReadOnlyList<HoldsDocumentPrice>? Prices = null,
    bool ChangedForWall = false,
    string? WallImageSha = null,
    IReadOnlyList<HoldsDocumentModel>? Models = null)
{
    /// <summary>The answer for a view the service shaped for the caller.</summary>
    public static DeviceHoldProduct Of(HoldProductView view, Guid? wallId = null) => new(
        view.Id,
        view.ManufacturerId,
        view.Manufacturer,
        view.Name,
        view.BuyUrl,
        view.ImageSha,
        view.Approval.ToString(),
        HoldMountNames.Of(view.Mounts),
        view.SetMembers.Count == 0 ? null : [.. view.SetMembers.Select(m => new HoldsDocumentSetHold(m.Id, m.Name))],
        view.Prices.Count == 0 ? null : [.. view.Prices.Select(p => new HoldsDocumentPrice(p.Region.ToString(), p.Amount, p.Currency))],
        view.Own != WallProductFields.None,
        view.WallImageSha,
        wallId is { } wall
            ? [.. view.Models.Select(m => new HoldsDocumentModel(m.SetMember, m.Url(wall, view.Id), m.Sha256, m.Bytes, m.OwnOfThisWall))]
            : []);
}
