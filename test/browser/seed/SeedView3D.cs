// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// Theo's two walls for the companion app's 3D view (device-view3d.spec.mjs): each has an active geometry model that
/// parses (one flat facet, v1), so the 3D page renders for its members. The spec opens one of them with a one-time
/// session and checks that the session counts nowhere else, not even on Theo's other wall.
/// </summary>
internal static class SeedView3D
{
    private const string Geometry = """
        {
          "version": 1, "units": "mm", "markerSizeMm": 125.0,
          "segments": [
            { "index": 1, "name": "slab",
              "facets": [ { "id": "1", "origin": [0, 0, 0], "u": [1, 0, 0], "v": [0, 0, 1], "normal": [0, -1, 0],
                "extentMm": { "aMin": 0, "aMax": 2000, "bMin": 0, "bMax": 3000 } } ] }
          ],
          "markers": []
        }
        """;

    /// <summary>Gives <paramref name="wallId"/> an active geometry model that the 3D view can render.</summary>
    public static void AddGeometry(BlocwerkDbContext db, Guid wallId)
    {
        db.WallGeometryModels.Add(new WallGeometryModel { WallId = wallId, Json = Geometry, Source = "browser-seed", IsActive = true });
    }
}
