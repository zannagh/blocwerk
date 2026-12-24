// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The view that shows which boulders use a hold.</summary>
public partial class WallPhotoEditor
{
    /// <summary>
    /// Enters the read-only usage tool, loading the map on first use. Leaving restores
    /// whichever editing tool was active before, so it doubles as a quick peek.
    /// </summary>
    private async Task ToggleUsageMode()
    {
        if (_showUsage)
        {
            SetMode(_modeBeforeUsage);
            return;
        }

        _modeBeforeUsage = _mode;

        // SetMode clears _showUsage, so the flag is raised AFTER parking the tool.
        SetMode(HoldTouchupTool.None);
        _showUsage = true;

        // Always refetch: boulders may have changed since the tool was last opened.
        _holdUsage = null;

        if (OnRequestHoldUsage != null)
        {
            _holdUsage = await OnRequestHoldUsage();
        }
    }

    private static string UsageDotClass(HoldType type) => type switch
    {
        HoldType.Start => "start",
        HoldType.Top => "top",
        _ => "normal",
    };

    private List<HoldUsageRef> UsageFor(Guid holdId) =>
        _holdUsage != null && _holdUsage.TryGetValue(holdId, out var refs) ? refs : [];

    private int UnusedHoldCount => Holds.Count(h => UsageFor(h.Id).Count == 0);
}
