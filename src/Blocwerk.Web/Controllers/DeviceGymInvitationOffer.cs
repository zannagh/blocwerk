// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Controllers;

/// <summary>What an invitation to help run a gym offers whoever opened it. It names nobody.</summary>
/// <param name="GymId">The gym.</param>
/// <param name="GymName">Its name.</param>
/// <param name="GymAddress">Its address.</param>
/// <param name="Role">The role they would get: Admin or Moderator.</param>
/// <param name="ExpiresAt">When the link stops working.</param>
/// <param name="AlreadyHeld">True when they hold this role in the gym, or a higher one, already.</param>
public sealed record DeviceGymInvitationOffer(
    Guid GymId, string GymName, string GymAddress, string Role, DateTimeOffset ExpiresAt, bool AlreadyHeld)
{
    /// <summary>The app's shape of <paramref name="offer"/>.</summary>
    public static DeviceGymInvitationOffer From(GymInvitationOffer offer) => new(
        offer.GymId, offer.GymName, offer.GymAddress, offer.Role.ToString(), offer.ExpiresAt, offer.AlreadyHeld);
}
