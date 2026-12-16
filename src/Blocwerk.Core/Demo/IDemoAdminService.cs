// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Demo;

/// <summary>
/// The app admin's demo actions: make a demo from a wall, refresh it in place, and look over every name and photo it
/// copies. Every call refuses anybody but an app admin of the installation (<see cref="UnauthorizedAccessException"/>),
/// whatever page or route is in front of it.
/// </summary>
public interface IDemoAdminService
{
    /// <summary>Whether the signed-in user is an app admin (no refusal: the card asks before it shows).</summary>
    /// <param name="ct">Cancellation.</param>
    /// <returns>True for an app admin.</returns>
    Task<bool> IsAppAdminAsync(CancellationToken ct);

    /// <summary>The demo card of <paramref name="wallId"/>: its source when it is a demo, else the demo made from it.</summary>
    /// <param name="wallId">The page's wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The card.</returns>
    Task<DemoCard> CardAsync(Guid wallId, CancellationToken ct);

    /// <summary>
    /// Makes a demo of <paramref name="sourceWallId"/>; refused when one exists already. Nobody reads it (it has no share
    /// token) until its first look-over is saved.
    /// </summary>
    /// <param name="sourceWallId">The wall to copy.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The new demo.</returns>
    Task<DemoCopyResult> CreateAsync(Guid sourceWallId, CancellationToken ct);

    /// <summary>Copies the demo's source again into it, in place.</summary>
    /// <param name="demoWallId">The demo wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>What the demo holds now.</returns>
    Task<DemoCopyResult> RefreshAsync(Guid demoWallId, CancellationToken ct);

    /// <summary>The look-over list of the demo.</summary>
    /// <param name="demoWallId">The demo wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The list.</returns>
    Task<DemoLookOverSheet> LookOverAsync(Guid demoWallId, CancellationToken ct);

    /// <summary>
    /// Stores the admin's decisions (each replaces the one stored for the same name or photo; a name with no new name and
    /// a kept photo remove it) and refreshes the demo so they show, in one transaction: a failed refresh stores nothing.
    /// The first save puts the demo live (gives it its share token).
    /// </summary>
    /// <param name="demoWallId">The demo wall.</param>
    /// <param name="edits">The decisions.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>What the demo holds now.</returns>
    Task<DemoCopyResult> SaveLookOverAsync(Guid demoWallId, IReadOnlyList<DemoLookOverEdit> edits, CancellationToken ct);

    /// <summary>
    /// A photo on the look-over list, cleaned as the demo would show it: the source wall's photo or any of its panels'
    /// (an earlier one included) with the hash <paramref name="sha"/>.
    /// </summary>
    /// <param name="demoWallId">The demo wall.</param>
    /// <param name="sha">The photo's hash in hex.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The photo, or null for none.</returns>
    Task<(byte[] Bytes, string ContentType)?> PhotoAsync(Guid demoWallId, string sha, CancellationToken ct);
}
