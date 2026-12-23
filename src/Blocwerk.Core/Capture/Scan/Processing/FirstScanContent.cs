// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>What a wall's first scan brought onto it, from the record its update wrote in the same step.</summary>
/// <param name="ScanId">The scan.</param>
/// <param name="JobId">The job whose result was used.</param>
/// <param name="ModelId">The 3D model it made, the wall's active one.</param>
/// <param name="Recorded">False when the update could not write down what it brought: then nothing on the wall is known to be the scan's.</param>
/// <param name="Panels">The panels it brought.</param>
/// <param name="Holds">The holds it brought, by id: an edited one is still the scan's, a new one is not.</param>
internal sealed record FirstScanContent(
    Guid ScanId, Guid JobId, Guid ModelId, bool Recorded, IReadOnlyList<Guid> Panels, IReadOnlyList<Guid> Holds);
