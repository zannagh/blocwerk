// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Geometry.View3D;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Public;

/// <summary>The page's 3D drawing.</summary>
public sealed partial class PublicGuestReader
{
    /// <summary>The wall's model, and whether the 3D page can draw it.</summary>
    /// <param name="json">The active model as stored, or null without one.</param>
    /// <returns>The status, with the model only when it is <see cref="Wall3DViewStatus.Ok"/>.</returns>
    internal static (Wall3DViewStatus Status, WallGeometryDocument? Model) ModelOf(string? json)
    {
        if (json is null)
        {
            return (Wall3DViewStatus.NoGeometry, null);
        }

        try
        {
            var model = WallGeometryDocument.Parse(json);
            if (model.Version == 1)
            {
                return (Wall3DViewStatus.Ok, model);
            }
        }
        catch (JsonException)
        {
            // Same unavailable state as an unsupported model version.
        }

        return (Wall3DViewStatus.InvalidGeometry, null);
    }

    // The schematic needs only geometry. The photo viewer reads live scan imagery separately.
    private static Wall3DViewResult Schematic(Wall wall, string? json, Guid? boulder, List<HoldLinkPair> links)
    {
        var (status, model) = ModelOf(json);
        return model is null
            ? new(status, wall.Name)
            : new(status, wall.Name, Wall3DViewBuilder.Build(wall, model, boulder, holdLinks: links));
    }
}
