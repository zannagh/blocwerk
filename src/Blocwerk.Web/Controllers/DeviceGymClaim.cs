// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Controllers;

/// <summary>A claim on a gym as the person who made it reads it in the companion app.</summary>
/// <param name="Id">The claim.</param>
/// <param name="GymId">The gym.</param>
/// <param name="GymName">Its name.</param>
/// <param name="Relation">Climber, Staff or Operator.</param>
/// <param name="Reason">Why the person should maintain it.</param>
/// <param name="Status">Pending, Approved, Declined or Withdrawn.</param>
/// <param name="CreatedAt">When it was made.</param>
/// <param name="Answer">Why it was declined, or null.</param>
public sealed record DeviceGymClaim(Guid Id, Guid GymId, string GymName, string Relation, string Reason, string Status, DateTimeOffset CreatedAt, string? Answer)
{
    /// <summary>The app's shape of <paramref name="claim"/>, without what only app admins read.</summary>
    public static DeviceGymClaim From(GymClaimView claim) => new(
        claim.Id, claim.GymId, claim.GymName, claim.Relation.ToString(), claim.Reason, claim.Status.ToString(), claim.CreatedAt, claim.Answer);
}
