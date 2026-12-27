// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Whether the caller has starred a gym, after a change.</summary>
/// <param name="GymId">The gym.</param>
/// <param name="Favourite">True while it is starred.</param>
public sealed record DeviceGymFavourite(Guid GymId, bool Favourite);
