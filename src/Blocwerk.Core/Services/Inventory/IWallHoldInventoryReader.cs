// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Inventory;

/// <summary>Reads a wall's hold inventory for the Server page: who may see it, and the documents it is grouped from.</summary>
public interface IWallHoldInventoryReader
{
    /// <summary>
    /// The wall's holds and panels as the holds and wall documents carry them, when the caller may view the wall: a
    /// member (a guest included), a share link's viewer, a kiosk tablet on its own wall, or a visitor of that wall.
    /// </summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="shareToken">The share link's token on a shared route, else null.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The read, or why there is none.</returns>
    Task<WallHoldInventoryRead> ReadAsync(Guid wallId, string? shareToken, CancellationToken ct = default);
}
