// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>What a merge would do, as the admin reads it before confirming; nothing is written.</summary>
/// <param name="Differences">What the two say differently (a product merge only).</param>
/// <param name="Holds">The holds that would move.</param>
/// <param name="HoldWalls">The walls those are on.</param>
/// <param name="HoldsLosingName">The live holds that would lose their set name.</param>
/// <param name="Walls">The walls of the holds that lose their set name.</param>
/// <param name="Seen">A fingerprint of all of it and of both entries, to send back with the merge.</param>
/// <param name="Notes">Everything else that goes away.</param>
public sealed record ProductMergePreview(
    IReadOnlyList<ProductMergeDifference> Differences,
    int Holds,
    int HoldWalls,
    int HoldsLosingName,
    int Walls,
    IReadOnlyList<string> Notes,
    string Seen = "");
