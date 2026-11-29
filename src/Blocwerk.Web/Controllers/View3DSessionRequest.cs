// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Body of <c>POST /api/v1/walls/{w}/view3d/session</c>: the boulder to open on, or none for the wall.</summary>
public sealed record View3DSessionRequest(Guid? BoulderId);
