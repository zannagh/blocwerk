// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.ScanCarry;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// Lou's wall with a look-over open: a hold the update could not find (kept, used by a boulder) and a hold the scan did not
/// link, with its guess and the rule that asked. The deck's "it is here" and the scan card's reason line are tested on it.
/// </summary>
internal static class SeedLookOver
{
    public static void Add(BlocwerkDbContext db, Wall wall, WallPanel panel, Guid ownerId)
    {
        // As on the Busy wall: holds ahead of the wall's version are not current.
        wall.CurrentGeneration = panel.Generation;
        wall.LookOverPendingSince = DateTimeOffset.UtcNow.AddHours(-1);
        var holds = Enumerable.Range(0, 6).Select(i => new Hold
        {
            WallId = wall.Id, WallPanelId = panel.Id, Generation = panel.Generation, Name = $"Hold {i + 1}",
            X = 0.15 + (0.14 * i), Y = 0.3 + (0.08 * (i % 3)), Radius = 0.03,
        }).ToList();
        var (lost, unsure, guess) = (holds[1], holds[3], holds[4]);
        lost.KeptUnconfirmedGeneration = panel.Generation;
        db.Holds.AddRange(holds);

        var boulder = new Boulder { WallId = wall.Id, Name = "Look line", Grade = "6A", CreatedByUserId = ownerId, Generation = panel.Generation };
        db.Boulders.Add(boulder);
        db.BoulderHolds.AddRange(new BoulderHold { BoulderId = boulder.Id, HoldId = lost.Id }, new BoulderHold { BoulderId = boulder.Id, HoldId = unsure.Id });

        var scan = Finding(wall, panel, unsure, LookOverFindingKind.ScanUnsure);
        (scan.OtherHoldId, scan.DiscardReason) = (guess.Id, nameof(ScanReason.Colour));
        db.WallLookOverFindings.AddRange(Finding(wall, panel, lost, LookOverFindingKind.NotFound), scan);
    }

    private static WallLookOverFinding Finding(Wall wall, WallPanel panel, Hold hold, LookOverFindingKind kind) => new()
    {
        WallId = wall.Id,
        Generation = panel.Generation,
        Kind = kind,
        HoldId = hold.Id,
        PanelId = panel.Id,
        X = hold.X,
        Y = hold.Y,
        Radius = hold.Radius,
        BouldersAtApply = 1,
        HoldKept = kind == LookOverFindingKind.NotFound,
    };
}
