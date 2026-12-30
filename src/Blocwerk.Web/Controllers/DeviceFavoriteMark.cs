// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The caller's favourite mark on a boulder.</summary>
/// <param name="Favorite">True when it is a favourite.</param>
public sealed record DeviceFavoriteMark(bool Favorite);
