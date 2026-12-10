// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Contracts.Documents;

/// <summary>A shared hold product that one of the document's holds is (<see cref="HoldsDocumentHold.Product"/>).</summary>
/// <param name="Id">The product.</param>
/// <param name="Manufacturer">Its manufacturer's name.</param>
/// <param name="Name">Its name.</param>
/// <param name="BuyUrl">Where to buy it (an http or https address), if known.</param>
/// <param name="ImageSha">
/// The picture's SHA-256 in lower-case hex, if it has one: fetch it at <c>/api/hold-products/{id}/image</c>, and the hash
/// tells a cached copy is still current.
/// </param>
public sealed record HoldsDocumentProduct(Guid Id, string Manufacturer, string Name, string? BuyUrl, string? ImageSha);
