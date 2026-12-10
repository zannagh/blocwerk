// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>A product in the app admins' approval queue.</summary>
/// <param name="Product">The product as its creator sees it: the live values, and a waiting proposal if that is what is asked.</param>
/// <param name="NewManufacturer">True when its manufacturer waits too: approving the product approves it.</param>
/// <param name="Creator">Who asked, by their shown name; null once that account is gone.</param>
/// <param name="Walls">The walls where a live hold is this product, by name.</param>
/// <param name="Version">What was shown (<see cref="HoldProductReviewVersion"/>): send it back with the decision.</param>
public sealed record HoldProductReview(HoldProductView Product, bool NewManufacturer, string? Creator, IReadOnlyList<string> Walls, string Version);
