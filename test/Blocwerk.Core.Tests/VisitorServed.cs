// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests;

/// <summary>What the visitor avatar route answered.</summary>
/// <param name="Bytes">The body.</param>
/// <param name="ContentType">The content type.</param>
/// <param name="CacheControl">The cache header.</param>
internal sealed record VisitorServed(byte[] Bytes, string? ContentType, string CacheControl);
