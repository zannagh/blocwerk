// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>A request for a gym, as the person who asked or an app admin reads it.</summary>
/// <param name="Id">The request.</param>
/// <param name="Name">The gym's name.</param>
/// <param name="Address">Its address or town.</param>
/// <param name="Website">Its website, or null.</param>
/// <param name="Relation">What the person has to do with the gym.</param>
/// <param name="Reason">Why it should be added.</param>
/// <param name="Status">Where the request stands.</param>
/// <param name="CreatedAt">When it was made.</param>
/// <param name="Answer">Why it was declined, or null.</param>
/// <param name="GymId">The gym an approval created, while it exists.</param>
/// <param name="AskedBy">Who asked; only app admins read it.</param>
/// <param name="CanApprove">False when the account that asked is suspended; only app admins read it.</param>
public sealed record GymRequestView(
    Guid Id, string Name, string Address, string? Website, GymRelation Relation, string Reason, GymRequestStatus Status, DateTimeOffset CreatedAt,
    string? Answer, Guid? GymId, string? AskedBy = null, bool CanApprove = false);
