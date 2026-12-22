// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Body of <c>POST /api/v1/gyms/{gymId}/sessions</c> and of <c>POST /api/v1/me/sessions/grades</c>; may be left out.</summary>
public sealed class DeviceGymSessionRequest
{
    /// <summary>Optional replay key, unique per user: the same key again answers the session already started. Never the empty id.</summary>
    public Guid? ClientRequestId { get; set; }
}
