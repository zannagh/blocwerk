// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>An unanswered invitation, as the gym's admins read it.</summary>
/// <param name="Id">The invitation.</param>
/// <param name="Role">The role it gives.</param>
/// <param name="CreatedAt">When it was made.</param>
/// <param name="ExpiresAt">When its link stops working.</param>
public sealed record GymInvitationView(Guid Id, GymRole Role, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);
