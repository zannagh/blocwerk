// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>A shape's file that the reader may have.</summary>
/// <param name="Path">Where it lies.</param>
/// <param name="Sha256">Its hash: the ETag.</param>
/// <param name="Bytes">Its size.</param>
public sealed record HoldModelFile(string Path, byte[] Sha256, int Bytes);
