// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>A hold product as the editors and pages show it.</summary>
/// <param name="Id">The product.</param>
/// <param name="ManufacturerId">Its manufacturer.</param>
/// <param name="Manufacturer">The manufacturer's name.</param>
/// <param name="Name">The product's name.</param>
/// <param name="BuyUrl">Where to buy it, if known.</param>
/// <param name="ImageSha">The picture's SHA-256 as lower-case hex, or null without one.</param>
public sealed record HoldProductView(Guid Id, Guid ManufacturerId, string Manufacturer, string Name, string? BuyUrl, string? ImageSha);
