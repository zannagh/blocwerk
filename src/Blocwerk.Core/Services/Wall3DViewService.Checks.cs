// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Geometry.View3D;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>The checks every 3D view starts with, shared by the build and the status the app asks for.</summary>
public sealed partial class Wall3DViewService
{
    /// <summary>
    /// The checks every view starts with: the wall as this viewer may see it, update mode, and an active geometry model
    /// that parses. A refusal, or the wall with its parsed model.
    /// </summary>
    private async Task<(Wall3DViewResult? Refusal, Wall Wall, WallGeometryDocument Doc, string Json)> CheckAsync(
        Guid wallId,
        string? shareToken,
        CancellationToken ct)
    {
        var wall = await LoadVisibleWallAsync(wallId, shareToken);
        if (wall is null)
        {
            return (new Wall3DViewResult(Wall3DViewStatus.NotFound), null!, null!, null!);
        }

        // Update mode hides the wall from everyone except the admin who switched it on (WallDetail), and from the 3D
        // view the app opened for that admin.
        if (wall.UnderMaintenance && await UpdateModeViewerAsync() != wall.MaintenanceByUserId)
        {
            return (new Wall3DViewResult(Wall3DViewStatus.UnderMaintenance, wall.Name), wall, null!, null!);
        }

        var json = await LoadActiveGeometryJsonAsync(wall.Id, ct);
        if (json is null)
        {
            return (new Wall3DViewResult(Wall3DViewStatus.NoGeometry, wall.Name), wall, null!, null!);
        }

        var doc = ParseGeometry(wall.Id, json);
        return doc is null
            ? (new Wall3DViewResult(Wall3DViewStatus.InvalidGeometry, wall.Name), wall, null!, json)
            : (null, wall, doc, json);
    }

    private WallGeometryDocument? ParseGeometry(Guid wallId, string json)
    {
        try
        {
            var doc = WallGeometryDocument.Parse(json);
            if (doc.Version == 1)
            {
                return doc;
            }

            logger.LogWarning("Active geometry model of wall {WallId} has unknown schema version {Version}", wallId, doc.Version);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Active geometry model of wall {WallId} does not parse", wallId);
        }

        return null;
    }

    /// <summary>
    /// Whose update-mode standing applies: the signed-in user, or for a 3D view the app opened (an anonymous visit of
    /// <see cref="WallVisitScope.View3D"/> scope) the member it was opened for.
    /// </summary>
    private async Task<Guid> UpdateModeViewerAsync()
    {
        var user = await CurrentUserIdOrEmptyAsync();
        if (user == Guid.Empty && KioskViewing.IsVisitor(kioskContext) && kioskContext!.VisitorScope == WallVisitScope.View3D)
        {
            return kioskContext.VisitorCreatorId ?? Guid.Empty;
        }

        return user;
    }
}
