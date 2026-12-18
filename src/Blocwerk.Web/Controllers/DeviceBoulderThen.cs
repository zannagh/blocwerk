// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;

namespace Blocwerk.Web.Controllers;

/// <summary>A boulder's holds as they were at an earlier generation of its wall: what the "Then" view draws.</summary>
/// <param name="Generation">
/// The generation the holds are of; null when the boulder has no older state to show, or none of its holds maps to a
/// hold of the generation asked for.
/// </param>
/// <param name="Holds">The hold rows of that generation the boulder maps to, as the <c>holds</c> document spells a hold.</param>
/// <param name="BoulderHolds">The role and usage of each of <paramref name="Holds"/>, as the <c>boulders</c> document spells them.</param>
/// <param name="MissingHolds">How many of the boulder's holds map to no hold of that generation.</param>
public sealed record DeviceBoulderThen(
    int? Generation,
    IReadOnlyList<HoldsDocumentHold> Holds,
    IReadOnlyList<BouldersDocumentHold> BoulderHolds,
    int MissingHolds);
