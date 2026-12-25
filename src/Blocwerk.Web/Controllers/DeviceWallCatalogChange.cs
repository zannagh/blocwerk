// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of a PUT on one of a wall's own styles or hold types; what is left out stays.</summary>
/// <param name="Name">The new name.</param>
/// <param name="Hidden">Hide it, or bring it back.</param>
public sealed record DeviceWallCatalogChange(string? Name, bool? Hidden);
