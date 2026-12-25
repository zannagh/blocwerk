namespace Blocwerk.Core.Helpers;

/// <summary>
/// Foreshortening maths for rendering a wall photo. Pure and dependency-free so the
/// service layer, the renderers and the tests all agree on one projection.
/// </summary>
public static class WallProjection
{
    public static bool IsPointInPolygon(double px, double py, IReadOnlyList<(double X, double Y)>? polygon)
    {
        if (polygon == null || polygon.Count < 3)
        {
            return false;
        }

        var inside = false;
        var j = polygon.Count - 1;
        for (var i = 0; i < polygon.Count; i++)
        {
            if ((polygon[i].Y > py) != (polygon[j].Y > py) &&
                px < (((polygon[j].X - polygon[i].X) * (py - polygon[i].Y) / (polygon[j].Y - polygon[i].Y)) + polygon[i].X))
            {
                inside = !inside;
            }

            j = i;
        }

        return inside;
    }
}
