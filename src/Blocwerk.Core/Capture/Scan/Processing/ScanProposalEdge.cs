// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>A stretch of a surface's outline and what ends the surface there.</summary>
/// <param name="Facet">The surface's id.</param>
/// <param name="FromMm">One end in the front view, [x, z].</param>
/// <param name="ToMm">The other end.</param>
/// <param name="Kind"><c>fold</c>, <c>plainSurface</c>, <c>depthJump</c> or <c>coverageEnd</c> (the scan stops here).</param>
/// <param name="Sure">False only for <c>coverageEnd</c>: the wall may go on there.</param>
/// <param name="Neighbour">The surface on the other side of a fold, when the model has it.</param>
public sealed record ScanProposalEdge(string Facet, double[] FromMm, double[] ToMm, string Kind, bool Sure, string? Neighbour);
