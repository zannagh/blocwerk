// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>A reported thing as the report stores it.</summary>
/// <param name="WallId">The wall it is on; null for a gym.</param>
/// <param name="UserId">Who wrote or uploaded it (the person, for a person report); null when nobody is named.</param>
/// <param name="Snapshot">Its text as it is now, or null.</param>
/// <param name="GymId">The gym, when a gym is reported.</param>
/// <param name="InSection">Whether <paramref name="WallId"/> is a gym's section, whose reports go to the people who run the gym.</param>
internal sealed record ContentReportTarget(Guid? WallId, Guid? UserId, string? Snapshot, Guid? GymId = null, bool InSection = false);
