// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Controllers;

/// <summary>An unanswered invitation to help run a gym, as its admins read it in the companion app. Its link is shown only when it is made.</summary>
/// <param name="Id">The invitation.</param>
/// <param name="Role">The role it gives: Admin or Moderator.</param>
/// <param name="CreatedAt">When it was made.</param>
/// <param name="ExpiresAt">When its link stops working.</param>
public sealed record DeviceGymInvitation(Guid Id, string Role, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt)
{
    /// <summary>The app's shape of <paramref name="view"/>.</summary>
    public static DeviceGymInvitation From(GymInvitationView view) => new(view.Id, view.Role.ToString(), view.CreatedAt, view.ExpiresAt);
}
