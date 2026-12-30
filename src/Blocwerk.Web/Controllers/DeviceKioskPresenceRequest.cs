// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>PUT /api/v1/walls/{w}/kiosk/me</c>: a PIN, or that there is to be none.</summary>
public sealed class DeviceKioskPresenceRequest
{
    /// <summary>4 to 8 digits, in place of any PIN from before.</summary>
    public string? Pin { get; set; }

    /// <summary>True to be picked without a PIN, which takes one from before away.</summary>
    public bool WithoutPin { get; set; }
}
