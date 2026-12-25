// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.HoldProducts;

namespace Blocwerk.Web.Controllers;

/// <summary>A shared hold product, spelled as one of the <c>holds</c> document's <c>products</c>, with two more fields.</summary>
/// <param name="Id">The product.</param>
/// <param name="ManufacturerId">Its manufacturer.</param>
/// <param name="Manufacturer">The manufacturer's name.</param>
/// <param name="Name">The product's name.</param>
/// <param name="BuyUrl">Where to buy it, if known.</param>
/// <param name="ImageSha">The picture's SHA-256 in lower-case hex, if it has one.</param>
/// <param name="Approval">Approved, Waiting or Rejected.</param>
public sealed record DeviceHoldProduct(
    Guid Id,
    Guid ManufacturerId,
    string Manufacturer,
    string Name,
    string? BuyUrl,
    string? ImageSha,
    string Approval)
{
    /// <summary>The answer for a view the service shaped for the caller.</summary>
    public static DeviceHoldProduct Of(HoldProductView view) => new(
        view.Id, view.ManufacturerId, view.Manufacturer, view.Name, view.BuyUrl, view.ImageSha, view.Approval.ToString());
}
