// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>POST /api/v1/walls/{wallId}/update-undo</c>.</summary>
/// <param name="RecordId">The update, as the offer named it.</param>
/// <param name="Version">The offer's version: a wall that changed since is refused.</param>
public sealed record UndoUpdateRequest(Guid? RecordId, string? Version);
