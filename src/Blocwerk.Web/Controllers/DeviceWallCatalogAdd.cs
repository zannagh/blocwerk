// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of a POST that adds a boulder style or a hold type to a wall.</summary>
/// <param name="Name">The new one's name.</param>
public sealed record DeviceWallCatalogAdd(string? Name);
