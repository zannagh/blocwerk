// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>POST /api/v1/walls/requests</c>.</summary>
public sealed class DeviceWallRequestBody
{
    /// <summary>Why another wall is needed, at most 300 characters.</summary>
    public string? Reason { get; set; }
}
