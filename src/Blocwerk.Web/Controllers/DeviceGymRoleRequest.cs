// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>PUT /api/v1/gyms/{gymId}/members/{userId}</c>.</summary>
public sealed class DeviceGymRoleRequest
{
    /// <summary>Admin or Moderator.</summary>
    public string? Role { get; set; }
}
