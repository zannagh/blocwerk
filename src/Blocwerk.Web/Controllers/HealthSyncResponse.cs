// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Answer of <c>GET /api/v1/me/activities/sync</c>; complete is false when older activities were left out.</summary>
public sealed record HealthSyncResponse(IReadOnlyList<HealthSyncActivityResponse> Activities, bool Complete);
