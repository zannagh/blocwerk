// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;

namespace Blocwerk.Browser.Seed;

/// <summary>A few holds on the two panels of Wren's wall, whose owner is switched on for Wall Training (training-wall.spec).</summary>
internal static class SeedTrainingWall
{
    public static void Add(BlocwerkDbContext db, Guid wallId, Guid ownerId, Guid administratorId)
    {
        db.TrainingAccesses.Add(new TrainingAccess { UserId = ownerId, EnabledByUserId = administratorId, EnabledAt = DateTimeOffset.UtcNow });
        foreach (var panel in db.WallPanels.Local.Where(p => p.WallId == wallId).ToList())
        {
            for (var i = 0; i < 5; i++)
            {
                db.Holds.Add(new Hold { WallId = wallId, WallPanelId = panel.Id, X = 0.15 + (i * 0.17), Y = 0.3 + (i % 2 * 0.3), Radius = 0.03 });
            }
        }
    }
}
