// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// The chosen photos against the wall's panels, before a job is queued: the import later needs a photo for every live panel
/// (<see cref="WallBigUpdateService.ScanNeedsEveryPanel"/>) and places each photo on an existing one, so a run that would be
/// refused after hours is refused now, with the panel to fix. A wall without panels is not checked here.
/// </summary>
public sealed partial class WallScanProcessService
{
    private static async Task EnsurePhotosFitPanelsAsync(BlocwerkDbContext db, Guid wallId, IReadOnlyList<ScanJobPhoto> photos, CancellationToken ct)
    {
        var positions = await WallBigUpdateService.LoadPanelPositionsAsync(db, wallId);
        var live = (await LiveWallHolds.LoadPanelIdsAsync(db, wallId, ct))
            .Where(positions.ContainsKey).Select(id => positions[id]).ToHashSet();
        if (live.Count == 0)
        {
            return;
        }

        if (photos.FirstOrDefault(p => !live.Contains((p.Col, p.Row))) is { } stray)
        {
            throw new ScanUploadException(
                ScanUploadException.BadRequest, $"Panel ({stray.Col}, {stray.Row}) of {stray.Uploaded} is not one of the wall's panels; choose an existing panel.");
        }

        var chosen = photos.Select(p => (p.Col, p.Row)).ToHashSet();
        var uncovered = live.Where(at => !chosen.Contains(at)).OrderBy(at => at.Row).ThenBy(at => at.Col).ToList();
        if (uncovered.Count > 0)
        {
            var missing = uncovered[0];
            throw new ScanUploadException(
                ScanUploadException.BadRequest, $"No photo is chosen for the wall's panel ({missing.Col}, {missing.Row}); every panel needs one, or it would keep holds from before.");
        }
    }
}
