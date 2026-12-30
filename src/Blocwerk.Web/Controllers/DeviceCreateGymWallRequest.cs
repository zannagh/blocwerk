// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>POST /api/v1/gyms/{gymId}/walls</c>: a new wall, and what its owner confirms because a gym's wall is public.</summary>
public sealed class DeviceCreateGymWallRequest : DeviceCreateWallRequest
{
    /// <summary>Checklist: anyone can read the wall's name, photos, holds and published boulders without an account, and on the web also the comments and what people set and climbed.</summary>
    public bool? VisitorsSeeTheWall { get; set; }

    /// <summary>Checklist: the owner looked over the wall's photo (no person, face or private room), and does the same for each one added later.</summary>
    public bool? PhotosLookedOver { get; set; }

    /// <summary>Checklist: the members know; they are named only if their own account allows it, and everyone else appears on the web under a made-up name with the text of their comments.</summary>
    public bool? SettersAgreed { get; set; }
}
