// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Progress;

/// <summary>What the wall's own page says about a 3D scan that is on its way to the wall.</summary>
public interface IScanProgressService
{
    /// <summary>
    /// The wall's newest scan while it is under way or stopped, else null. Members see it while the scan makes the wall;
    /// the wall's admins also on a wall that already has content.
    /// </summary>
    Task<ScanProgress?> GetAsync(Guid wallId, CancellationToken ct);

    /// <summary>The wall's generation now: 0 while it is empty, and for a wall the caller may not see.</summary>
    Task<int> GenerationAsync(Guid wallId, CancellationToken ct);
}
