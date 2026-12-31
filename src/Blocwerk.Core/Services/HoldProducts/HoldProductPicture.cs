// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>A product picture the reader may see: what the image route answers a revalidation from, without its bytes.</summary>
/// <param name="ProductId">The live product it belongs to.</param>
/// <param name="Length">Its size in bytes.</param>
/// <param name="ContentType">Its content type.</param>
/// <param name="Sha256">Its hash: the ETag.</param>
/// <param name="Proposed">True for the picture of a proposed change.</param>
/// <param name="WallId">The wall whose own picture it is, or null for the shared one.</param>
public sealed record HoldProductPicture(Guid ProductId, int Length, string? ContentType, byte[] Sha256, bool Proposed, Guid? WallId = null);
