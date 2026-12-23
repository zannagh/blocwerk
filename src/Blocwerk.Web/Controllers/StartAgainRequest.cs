// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>POST /api/v1/walls/{wallId}/start-again</c>.</summary>
/// <param name="ScanId">The scan the offer named; another one is refused.</param>
public sealed record StartAgainRequest(Guid? ScanId);
