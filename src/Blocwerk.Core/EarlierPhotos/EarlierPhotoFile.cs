// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.EarlierPhotos;

/// <summary>The bytes of one earlier photo.</summary>
/// <param name="Sha">Their hash, in hex.</param>
/// <param name="Bytes">The photo.</param>
/// <param name="ContentType">Its content type.</param>
public sealed record EarlierPhotoFile(string Sha, byte[] Bytes, string ContentType);
