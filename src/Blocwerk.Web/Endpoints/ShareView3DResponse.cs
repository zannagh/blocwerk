// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// Answer of <c>GET /api/walls/{w}/view3d?token=</c>: the 3D view's status (<c>Ok</c>, <c>NoGeometry</c>,
/// <c>InvalidGeometry</c> or <c>UnderMaintenance</c>) and, when it is <c>Ok</c>, the web's share-link 3D page to open.
/// </summary>
/// <param name="Status">The status.</param>
/// <param name="Url">The page, or null when the view does not open.</param>
public sealed record ShareView3DResponse(string Status, string? Url);
