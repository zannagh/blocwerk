// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Today's project of a session.</summary>
/// <param name="BoulderId">The boulder.</param>
/// <param name="WallId">Its wall.</param>
/// <param name="Name">Its name.</param>
/// <param name="Grade">Its grade, for a circuit the one of one lap.</param>
/// <param name="LapGrades">A circuit's grades of two, three and more laps, as in the boulders document; null for any other boulder.</param>
public sealed record SessionProjectResponse(Guid BoulderId, Guid WallId, string Name, string? Grade, IReadOnlyList<string>? LapGrades = null);
