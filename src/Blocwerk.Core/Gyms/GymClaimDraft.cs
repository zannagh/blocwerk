// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>What a person fills in to claim a gym.</summary>
/// <param name="GymId">The gym.</param>
/// <param name="Relation">What they have to do with it.</param>
/// <param name="Reason">Why they should maintain it; required.</param>
public sealed record GymClaimDraft(Guid GymId, GymRelation Relation, string? Reason);
