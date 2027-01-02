// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Corrections;

/// <summary>
/// The pieces a scan was not sure of that were left out of a wall's 3D model, and adding one to a wall already in use.
/// Wall admins only, never on a kiosk tablet; asked again at every call.
/// </summary>
public interface IWallLeftOutService
{
    /// <summary>How many pieces could be added to the wall.</summary>
    /// <param name="wallId">The wall.</param>
    /// <returns>The number; 0 for a wall without a model or without such pieces.</returns>
    Task<int> CountAsync(Guid wallId);

    /// <summary>The wall's surfaces and the pieces left out, as the page shows them.</summary>
    /// <param name="wallId">The wall.</param>
    /// <returns>The state; null when the wall has no 3D model.</returns>
    Task<WallLeftOut?> GetAsync(Guid wallId);

    /// <summary>Makes one left-out piece a surface of the wall, as a new model version derived from the active one.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="pieceId">The piece.</param>
    /// <param name="shownModelId">The model the person looked at; another active one refuses.</param>
    /// <returns>The name of the new surface.</returns>
    Task<string> AddAsync(Guid wallId, string pieceId, Guid shownModelId);
}
