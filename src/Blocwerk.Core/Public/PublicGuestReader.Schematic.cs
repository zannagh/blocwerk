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
    // The schematic needs only geometry. The photo viewer reads live scan imagery separately.
    private static Wall3DViewResult Schematic(Wall wall, string? json, Guid? boulder, List<HoldLinkPair> links)
    {
        if (json is null)
        {
            return new(Wall3DViewStatus.NoGeometry, wall.Name);
        }

        try
        {
            var model = WallGeometryDocument.Parse(json);
            if (model.Version == 1)
            {
                return new(Wall3DViewStatus.Ok, wall.Name, Wall3DViewBuilder.Build(wall, model, boulder, holdLinks: links));
            }
        }
        catch (JsonException)
        {
            // Same unavailable state as an unsupported model version.
        }

        return new(Wall3DViewStatus.InvalidGeometry, wall.Name);
    }
}
