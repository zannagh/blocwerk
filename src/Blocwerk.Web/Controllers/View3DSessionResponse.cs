// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>
/// Answer of <c>POST /api/v1/walls/{w}/view3d/session</c>: the absolute URL for the app's web view, carrying a one-time
/// token, and when that token stops working (a minute).
/// </summary>
public sealed record View3DSessionResponse(string Url, DateTimeOffset ExpiresAt);
