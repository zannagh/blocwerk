// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>A wall's whole catalog of boulder styles or of hold types.</summary>
/// <param name="Entries">The built-in ones, then the wall's own, hidden ones included.</param>
/// <param name="CanAdd">How many more of its own the wall can have.</param>
public sealed record DeviceWallCatalogResponse(IReadOnlyList<DeviceWallCatalogEntry> Entries, int CanAdd);
