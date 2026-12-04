// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>EXPERIMENTAL. A point on a facet of the wall model.</summary>
/// <param name="FacetId">The facet.</param>
/// <param name="A">Along the facet's u axis, mm.</param>
/// <param name="B">Along the facet's v axis, mm.</param>
public sealed record ScanPlanePoint(string FacetId, double A, double B);
