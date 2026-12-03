// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Today's project of a session.</summary>
public sealed record SessionProjectResponse(Guid BoulderId, Guid WallId, string Name, string? Grade);
