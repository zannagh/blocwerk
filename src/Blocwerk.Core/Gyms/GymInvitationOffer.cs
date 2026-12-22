// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>What the person who opened an invitation reads before they answer. It names nobody.</summary>
/// <param name="GymId">The gym.</param>
/// <param name="GymName">Its name.</param>
/// <param name="GymAddress">Its address.</param>
/// <param name="Role">The role they would get.</param>
/// <param name="ExpiresAt">When the link stops working.</param>
/// <param name="AlreadyHeld">True when they hold this role in the gym, or a higher one, already.</param>
public sealed record GymInvitationOffer(Guid GymId, string GymName, string GymAddress, GymRole Role, DateTimeOffset ExpiresAt, bool AlreadyHeld);
