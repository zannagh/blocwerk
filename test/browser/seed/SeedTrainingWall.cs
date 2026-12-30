// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Walls;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// A few holds on the two panels of a wall of Wren's, who is switched on for Wall Training (training-wall.spec). With
/// <see cref="AwaitLookOver"/> the wall's switch is on already and its look-over waits to be finished.
/// </summary>
internal static class SeedTrainingWall
{
    public static void AwaitLookOver(BlocwerkDbContext db, Wall wall, Guid ownerId)
    {
        wall.LookOverPendingSince = DateTimeOffset.UtcNow;
        wall.LookOverGeneration = wall.CurrentGeneration;
        db.WallTrainingConsents.Add(new WallTrainingConsent
        {
            WallId = wall.Id, GivenByUserId = ownerId, GivenAt = DateTimeOffset.UtcNow, TextVersion = TrainingWallStatement.Version,
        });
    }

    /// <summary>With <paramref name="noticeRead"/> false the owner has not read what the photos are used for yet.</summary>
    public static void Add(BlocwerkDbContext db, Guid wallId, Guid ownerId, Guid administratorId, bool noticeRead = true)
    {
        if (noticeRead)
        {
            db.TrainingNoticeReads.Add(new TrainingNoticeRead { UserId = ownerId, TextVersion = TrainingNotice.Version, ReadAt = DateTimeOffset.UtcNow });
        }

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
