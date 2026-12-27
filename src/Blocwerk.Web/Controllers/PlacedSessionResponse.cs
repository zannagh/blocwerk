// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>A session wherever it is: the session as every route answers it, and which kind of place it has.</summary>
public sealed record PlacedSessionResponse : SessionResponse
{
    public PlacedSessionResponse(SessionResponse session, Guid? activityId = null)
        : base(session)
    {
        ActivityId = activityId;
    }

    /// <summary>The session's activity, where its climbs are listed (<c>GET /api/v1/me/activities/{id}</c>); null while it has none.</summary>
    public Guid? ActivityId { get; init; }

    /// <summary><c>wall</c>, <c>gym</c> or <c>none</c> (logged by grade in no gym): which of <c>wallId</c> and <c>gymId</c> is set.</summary>
    public string Place => WallId is not null ? "wall" : GymId is not null ? "gym" : "none";
}
