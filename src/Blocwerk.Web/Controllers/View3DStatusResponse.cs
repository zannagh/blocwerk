// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Answer of <c>GET /api/v1/walls/{w}/view3d</c>: <c>Ok</c>, <c>NoGeometry</c>, <c>InvalidGeometry</c> or <c>UnderMaintenance</c>.</summary>
public sealed record View3DStatusResponse(string Status);
