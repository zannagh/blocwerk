// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Sessions;

/// <summary>The boulder a session is about today, as the session page shows it.</summary>
public sealed record SessionProject(Guid BoulderId, Guid WallId, string Name, string? Grade, List<string>? LapGrades = null);
