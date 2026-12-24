// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan.Processing;

namespace Blocwerk.Core.Tests.Scan.ModelCheck;

/// <summary>Proposals as the page that checks a scan's 3D model gets them, without a wall behind.</summary>
internal static class ModelCheckProposals
{
    /// <summary>A main surface of 3 × 2.6 m at 30°, and the pieces.</summary>
    public static ScanModelProposal With(params ScanProposalFacet[] unsure) => new(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 3000, 2600, 30, [Facet("0", "Main surface", 3000, 2600, [[0, 0], [3000, 0], [3000, 2600], [0, 2600]], 30.2)], unsure, [], []);

    /// <summary>A piece the scan is not sure of, 1 × 2 m, seen from the front unless <paramref name="front"/> says otherwise.</summary>
    public static ScanProposalFacet Piece(string id, string? reason = "no holds", List<double[]>? front = null) =>
        Facet(id, id, 1000, 2000, front ?? [[3000, 0], [4000, 0], [4000, 2000], [3000, 2000]], 0, reason);

    /// <summary>A surface.</summary>
    public static ScanProposalFacet Facet(string id, string name, double width, double height, List<double[]> front, double? angle, string? reason = null) =>
        new(id, name, angle, 0, width, height, front, reason, null);
}
