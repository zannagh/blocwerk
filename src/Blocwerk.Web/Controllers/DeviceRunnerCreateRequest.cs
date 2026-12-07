// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>POST /api/v1/walls/{w}/runners</c>.</summary>
public sealed class DeviceRunnerCreateRequest
{
    /// <summary>The runner's name, as typed on the web card.</summary>
    public string? Name { get; set; }
}
