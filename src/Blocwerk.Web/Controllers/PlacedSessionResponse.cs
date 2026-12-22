// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>A session wherever it is: the session as every route answers it, and which kind of place it has.</summary>
public sealed record PlacedSessionResponse : SessionResponse
{
    public PlacedSessionResponse(SessionResponse session)
        : base(session)
    {
    }

    /// <summary><c>wall</c>, <c>gym</c> or <c>none</c> (logged by grade in no gym): which of <c>wallId</c> and <c>gymId</c> is set.</summary>
    public string Place => WallId is not null ? "wall" : GymId is not null ? "gym" : "none";
}
