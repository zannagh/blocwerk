// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The caller's star rating of a boulder.</summary>
/// <param name="Stars">1 to 5, or null when cleared.</param>
public sealed record DeviceRatingMark(int? Stars);
