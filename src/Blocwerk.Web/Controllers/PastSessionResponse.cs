// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Answer of <c>POST /api/v1/me/sessions/past</c>.</summary>
/// <param name="Session">The session, ended.</param>
/// <param name="Activity">Its history entry.</param>
public sealed record PastSessionResponse(PlacedSessionResponse Session, ActivityDetailResponse? Activity);
