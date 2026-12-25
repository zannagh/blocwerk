// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>
/// The picture a floor of a gym's map is traced from. For the gym's admins and moderators alone, never on a kiosk tablet, and
/// without anything that says who put it there.
/// </summary>
public interface IGymPlanPictureService
{
    /// <summary>Stores a floor's picture, upright, scaled down and without metadata, over one that is there.</summary>
    Task PutAsync(Guid gymId, Guid floorId, byte[] upload, CancellationToken ct = default);

    /// <summary>The floor's picture as a JPEG, or null when it has none.</summary>
    Task<byte[]?> GetAsync(Guid gymId, Guid floorId, CancellationToken ct = default);

    /// <summary>Takes the floor's picture away.</summary>
    Task RemoveAsync(Guid gymId, Guid floorId, CancellationToken ct = default);
}
