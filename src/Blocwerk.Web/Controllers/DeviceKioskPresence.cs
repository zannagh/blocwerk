// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Whether the companion app's user can be picked on a wall's kiosk tablet.</summary>
/// <param name="Appears">True when the tablet lists them.</param>
/// <param name="HasPin">True when picking them takes their PIN.</param>
public sealed record DeviceKioskPresence(bool Appears, bool HasPin);
