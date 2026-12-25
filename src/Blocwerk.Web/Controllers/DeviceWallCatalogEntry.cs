// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>One boulder style or hold type of a wall, as its settings page lists it.</summary>
/// <param name="Flag">Its bit in a boulder's value, as the <c>boulders</c> document carries it.</param>
/// <param name="Name">The name boulders show.</param>
/// <param name="Hidden">Not offered for tagging or browsing; only one of the wall's own can be.</param>
/// <param name="Own">True for one the wall added, the only kind that can be renamed or hidden.</param>
public sealed record DeviceWallCatalogEntry(int Flag, string Name, bool Hidden, bool Own);
