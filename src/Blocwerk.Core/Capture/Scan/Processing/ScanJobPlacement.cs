// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// How a scan job is placed. The job always says <see cref="Auto"/>; the server works out what the runner will make of
/// it (markers when the wall has them on and the model has sheets, else the holds) for older runners and for the start check.
/// </summary>
internal static class ScanJobPlacement
{
    public const string Auto = "auto";

    /// <summary>The runner refuses a placement by holds with fewer than this.</summary>
    public const int MinHolds = 12;

    public static bool ByMarkers(bool wallMarkers, string modelJson) => wallMarkers && HasSheets(modelJson);

    public static string TooFewHolds(int holds) =>
        $"This scan would be placed by the wall's holds, and only {holds} of them have a position on the 3D model "
        + $"(at least {MinHolds} are needed). If printed markers are on the wall and in its 3D model, switch them on for this wall.";

    private static bool HasSheets(string modelJson)
    {
        try
        {
            return JsonNode.Parse(modelJson) is JsonObject root && root["markers"] is JsonArray { Count: > 0 };
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }
}
