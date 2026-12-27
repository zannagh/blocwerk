// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>What the companion app sends to star a gym or take the star back.</summary>
/// <param name="Favourite">True to star the gym, false to take the star back.</param>
public sealed record DeviceGymFavouriteRequest(bool? Favourite);
