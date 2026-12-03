// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Answer of <c>POST /api/v1/me/sessions/{id}/finish</c>.</summary>
/// <param name="Session">The session, ended.</param>
/// <param name="AutoClosed">Whether it was closed as forgotten: its end is the last sign of climbing.</param>
/// <param name="Activity">Its history entry; null when it has none (under 10 minutes, or forgotten).</param>
public sealed record SessionFinishResponse(SessionResponse Session, bool AutoClosed, ActivityDetailResponse? Activity);
