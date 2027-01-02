// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan.Processing;

namespace Blocwerk.Core.Capture.Corrections;

/// <summary>A wall's surfaces and the pieces its scan left out, in the front view of the active model.</summary>
/// <param name="WallName">The wall.</param>
/// <param name="ModelId">The active model; adding names it.</param>
/// <param name="Surfaces">The surfaces the wall has.</param>
/// <param name="Pieces">The left-out pieces that can still be added.</param>
/// <param name="Block">Why nothing can be added now.</param>
public sealed record WallLeftOut(
    string WallName,
    Guid ModelId,
    IReadOnlyList<ScanProposalFacet> Surfaces,
    IReadOnlyList<LeftOutPiece> Pieces,
    LeftOutBlock Block);
