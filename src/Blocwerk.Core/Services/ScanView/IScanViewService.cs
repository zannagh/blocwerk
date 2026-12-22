// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.ScanView;

/// <summary>Reads a wall's scan imagery for the signed-in user.</summary>
public interface IScanViewService
{
    /// <summary>The wall's scan imagery; null when there is none or the caller may not see it.</summary>
    Task<ScanViewDocument?> GetAsync(Guid wallId, CancellationToken ct = default);

    /// <summary>The live scan for a visitor of a public wall, checked afresh on each read.</summary>
    Task<ScanViewDocument?> GetPublicAsync(Guid wallId, CancellationToken ct = default);
}
