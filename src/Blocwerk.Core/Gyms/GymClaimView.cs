// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>A claim on a gym, as the person who made it or an app admin reads it.</summary>
/// <param name="Id">The claim.</param>
/// <param name="GymId">The gym.</param>
/// <param name="GymName">Its name.</param>
/// <param name="GymAddress">Its address.</param>
/// <param name="Relation">What the person has to do with the gym.</param>
/// <param name="Reason">Why they should maintain it.</param>
/// <param name="Status">Where the claim stands.</param>
/// <param name="CreatedAt">When it was made.</param>
/// <param name="Answer">Why it was declined, or null.</param>
/// <param name="AskedBy">Who asked; only app admins read it.</param>
/// <param name="Maintainers">Who runs the gym now (names); only app admins read it.</param>
/// <param name="CanApprove">False when the account that asked is suspended or gone; only app admins read it.</param>
public sealed record GymClaimView(
    Guid Id, Guid GymId, string GymName, string GymAddress, GymRelation Relation, string Reason, GymRequestStatus Status, DateTimeOffset CreatedAt,
    string? Answer, string? AskedBy = null, IReadOnlyList<string>? Maintainers = null, bool CanApprove = false);
