// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;

namespace Blocwerk.Web.Endpoints;

/// <summary>The body of <c>POST …/scans/{scanId}/process</c>: the photos and their panels (null: the manifest's).</summary>
/// <param name="Photos">Each photo of the package to use, with its panel.</param>
public sealed record ScanProcessRequest(IReadOnlyList<ScanPanelPhoto>? Photos);
