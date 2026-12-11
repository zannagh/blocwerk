// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;

namespace Blocwerk.Core.Demo;

/// <summary>
/// The demo wall's tick counts and stars for anybody reading it, the web's share page included: on the demo they are
/// the made-up climbers', so a share link sees them there and nowhere else. Empty (or null) for any other wall.
/// </summary>
public interface IDemoStatsService
{
    /// <summary>Every boulder's counts on the demo wall <paramref name="wallId"/>, or none for another wall.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>Boulder id to counts.</returns>
    Task<IReadOnlyDictionary<Guid, BouldersDocumentStats>> ForWallAsync(Guid wallId, CancellationToken ct);

    /// <summary>One boulder's counts when it is on the demo wall, else null.</summary>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The counts, or null.</returns>
    Task<BouldersDocumentStats?> ForBoulderAsync(Guid boulderId, CancellationToken ct);
}
