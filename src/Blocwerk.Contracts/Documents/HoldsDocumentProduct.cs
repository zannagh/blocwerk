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
/// tells a cached copy is still current. This is the shared picture, whatever a wall shows.
/// </param>
/// <param name="Mounts">The ways to mount it, "Screw" and "Bolt"; left out when nobody said.</param>
/// <param name="Set">The holds of the set in order; left out when it is not a set.</param>
/// <param name="Prices">At most one price per region; left out without one.</param>
/// <param name="WallImageSha">
/// The hash of the picture this wall shows; left out for none. When it is not <paramref name="ImageSha"/>, fetch it at
/// <c>/api/hold-products/{id}/image?wall={wallId}&amp;v={hash}</c> (a share link adds its <c>token</c>).
/// </param>
/// <param name="Models">The 3D shapes this wall shows of it; left out without one.</param>
public sealed record HoldsDocumentProduct(
    Guid Id,
    string Manufacturer,
    string Name,
    string? BuyUrl,
    string? ImageSha,
    IReadOnlyList<string>? Mounts = null,
    IReadOnlyList<HoldsDocumentSetHold>? Set = null,
    IReadOnlyList<HoldsDocumentPrice>? Prices = null,
    string? WallImageSha = null,
    IReadOnlyList<HoldsDocumentModel>? Models = null);
