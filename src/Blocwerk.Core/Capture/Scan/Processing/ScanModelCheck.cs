// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>A scan's proposed 3D model for the page on which an admin of the wall confirms or drops it.</summary>
/// <param name="State">What there is to check.</param>
/// <param name="WallName">The wall; null for <see cref="ScanModelCheckState.NotWallAdmin"/>.</param>
/// <param name="WallAngle">The angle the wall's settings say now, which confirming replaces.</param>
/// <param name="FirstContent">The wall has nothing on it yet: confirming goes on to its holds, not to an update.</param>
/// <param name="OpenUpdate">Another update of the wall is open; until it is finished a confirmation is refused.</param>
/// <param name="Doubts">What the scan's own report leaves open about the model, read from the model itself: also for one proposed before that was written down.</param>
/// <param name="Proposal">The model that waits, for <see cref="ScanModelCheckState.Waits"/> and <see cref="ScanModelCheckState.WallHasOther"/>.</param>
public sealed record ScanModelCheck(
    ScanModelCheckState State, string? WallName = null, int WallAngle = 0, bool FirstContent = false, bool OpenUpdate = false,
    IReadOnlyList<ScanAskReason>? Doubts = null, ScanModelProposal? Proposal = null);
