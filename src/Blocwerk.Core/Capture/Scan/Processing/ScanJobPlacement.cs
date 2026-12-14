// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// How a scan job is placed. The job always says <see cref="Auto"/>; the server works out what the runner will make of
/// it (markers when the wall has them on and the model has sheets, else the holds) for older runners and for the start check.
/// </summary>
internal static class ScanJobPlacement
{
    public const string Auto = "auto";

    /// <summary>The runner refuses a placement by holds with fewer than this on the model's facets ...</summary>
    public const int MinHolds = 12;

    /// <summary>... or with fewer than this on the main wall.</summary>
    public const int MinMainHolds = 8;

    public static bool ByMarkers(bool wallMarkers, ScanJobModel model) => wallMarkers && model.HasSheets;

    /// <summary>Why the runner would refuse to place this by holds, or null. Counts as the runner does.</summary>
    public static string? HoldsRefusal(bool wallMarkers, ScanJobModel model, ScanJobHolds holds)
    {
        var onModel = holds.Items.Count(h => model.Facets.Contains(h.Facet));
        int? onMain = model.MainFacets is { } main ? holds.Items.Count(h => main.Contains(h.Facet)) : null;
        if (onModel >= MinHolds && onMain is null or >= MinMainHolds)
        {
            return null;
        }

        var why = wallMarkers
            ? "The wall's 3D model has no marker sheets"
            : "Printed markers are switched off for this wall";
        var mainNeed = onMain is null ? string.Empty : $", {MinMainHolds} of them on the main wall";
        var mainHas = onMain is null ? string.Empty : $", {onMain} of them on the main wall";
        return $"{why}, so this scan would be placed by the wall's holds. That needs at least {MinHolds} holds with a "
            + $"position on the 3D model{mainNeed}; there are {onModel}{mainHas}.";
    }
}
