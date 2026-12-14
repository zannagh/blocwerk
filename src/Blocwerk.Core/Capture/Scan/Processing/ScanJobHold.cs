// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// One known hold of <c>job.json</c>'s <c>holds.items</c>: the facet of the model it sits on and its centre in that
/// facet's millimetres (a along u, b along v), with its size when measured.
/// </summary>
public sealed record ScanJobHold(Guid Id, string Facet, double AMm, double BMm, double? WidthMm, double? HeightMm);
