// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>POST /api/v1/walls/{w}/kiosk/pairings</c>.</summary>
public sealed class DeviceKioskPairingRequest
{
    /// <summary>The six-digit code the tablet shows (or carries in its QR code).</summary>
    public string? Code { get; set; }
}
