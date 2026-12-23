// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Abstractions;

/// <summary>
/// The deleting side of <see cref="IImageVariantCache"/>, on its own: a service that removes a photo must delete its
/// renditions, but no service may read one (detection and matching must see the original).
/// </summary>
public interface IImageVariantEraser
{
    /// <summary>Deletes every rendition of the picture with this content hash (lowercase hex).</summary>
    /// <param name="sha">The hash.</param>
    /// <returns>How many files went.</returns>
    int DeleteHashed(string sha);

    /// <summary>Deletes every rendition cached under a legacy identity (<see cref="ImageVariantKey.Identity"/>), whatever its version.</summary>
    /// <param name="identity">The hashed identity.</param>
    /// <returns>How many files went.</returns>
    int DeleteIdentity(string identity);
}
