// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Where a wall's photo and 3D scan stand, as the wall page tells the caller.</summary>
/// <param name="Photo">The hold search of the first photo, or null when nothing is pending.</param>
/// <param name="Scan">The newest 3D scan, or null when the page says nothing about one.</param>
public sealed record DeviceWallStanding(DevicePhotoStanding? Photo, DeviceScanStanding? Scan);
