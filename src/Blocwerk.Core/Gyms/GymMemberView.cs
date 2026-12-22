// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>One of a gym's maintainers, as the others read them.</summary>
/// <param name="UserId">The person.</param>
/// <param name="Name">Their display name.</param>
/// <param name="Role">Admin or moderator.</param>
/// <param name="IsOwner">True for the gym's owner, who cannot be removed.</param>
/// <param name="Since">Since when they help run the gym; a later change of role leaves it.</param>
public sealed record GymMemberView(Guid UserId, string Name, GymRole Role, bool IsOwner, DateTimeOffset Since);
