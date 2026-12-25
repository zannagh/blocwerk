// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Controllers;

/// <summary>A suggestion of a gym as the person who made it reads it in the companion app.</summary>
/// <param name="Id">The request.</param>
/// <param name="Name">The gym's name.</param>
/// <param name="Address">Its address or town.</param>
/// <param name="Website">Its website, or null.</param>
/// <param name="Relation">Climber, Staff or Operator.</param>
/// <param name="Reason">Why it should be added.</param>
/// <param name="Status">Pending, Approved, Declined or Withdrawn.</param>
/// <param name="CreatedAt">When it was made.</param>
/// <param name="Answer">Why it was declined, or null.</param>
/// <param name="GymId">The gym an approval created, while it exists.</param>
public sealed record DeviceGymSuggestion(
    Guid Id, string Name, string Address, string? Website, string Relation, string Reason, string Status, DateTimeOffset CreatedAt, string? Answer, Guid? GymId)
{
    /// <summary>The app's shape of <paramref name="request"/>, without what only app admins read.</summary>
    public static DeviceGymSuggestion From(GymRequestView request) => new(
        request.Id, request.Name, request.Address, request.Website, request.Relation.ToString(), request.Reason, request.Status.ToString(), request.CreatedAt,
        request.Answer, request.GymId);
}
