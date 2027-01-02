// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan.Processing;

namespace Blocwerk.Core.Capture.Corrections;

/// <summary>A piece that can still be added.</summary>
/// <param name="Number">Its number among all the scan was not sure of; it stays when another is added.</param>
/// <param name="Facet">Where it is now, moved along with the model's corrections.</param>
/// <param name="NewName">The name it gets as a surface of the wall.</param>
public sealed record LeftOutPiece(int Number, ScanProposalFacet Facet, string NewName);
