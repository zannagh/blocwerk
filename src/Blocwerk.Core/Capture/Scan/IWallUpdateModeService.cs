// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// The former wall setting "3D scan updates": every wall takes scans, so it always reads
/// Scan and setting it changes nothing (kept for the released app). Owner and admins only, never from a kiosk.
/// </summary>
public interface IWallUpdateModeService
{
    /// <summary>The wall's mode and whether it may be switched back to panels now.</summary>
    Task<WallUpdateModeView> GetAsync(Guid wallId);

    /// <summary>Changes nothing; answers as <see cref="GetAsync"/> does.</summary>
    Task<WallUpdateModeView> SetAsync(Guid wallId, WallUpdateMode mode);
}
