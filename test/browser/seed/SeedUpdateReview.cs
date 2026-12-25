// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Refresh;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// An ordinary update that waits in the review: a wall with an old and a new photo, an old hold another one took the
/// place of (used by two boulders), one the new photo shows bare wall for, and two new holds.
/// </summary>
internal static class SeedUpdateReview
{
    // Fixed, so that a spec can open this update's step-by-step review by its address (tests/touchup-bar.spec.mjs).
    private static readonly Guid SessionId = new("7b0c4f2a-5d0e-4a39-9c1b-2f6a8d3e1c40");

    public static void Add(BlocwerkDbContext db, Wall wall, Guid ownerId)
    {
        var live = db.WallPanels.Local.Single(p => p.WallId == wall.Id);
        (wall.CurrentGeneration, live.Generation, wall.Photo, wall.PhotoContentType) = (1, 1, live.Photo, live.PhotoContentType);
        var staged = new WallPanel { WallId = wall.Id, Generation = 2, StagedPhoto = SeedImages.Jpeg(2048, 1024, 171), StagedPhotoContentType = "image/jpeg" };
        var replaced = Old("Big red sloper", 0.3);
        var removed = Old("Yellow crimp", 0.6);
        var other = Staged(0.3);
        var session = new WallUpdateSession { Id = SessionId, WallId = wall.Id, StagedGeneration = 2, CreatedByUserId = ownerId, Status = WallUpdateSessionStatus.Open };
        db.AddRange(
            staged, session, replaced, removed, other, Staged(0.45), Staged(0.8),
            Kept(replaced),
            Kept(removed),
            Card(UpdateExceptionKind.ReplacedByOther, replaced, other.Id),
            Card(UpdateExceptionKind.PossiblyRemoved, removed, null),
            new WallRefresh
            {
                WallId = wall.Id, CreatedByUserId = ownerId, Status = WallRefreshStatus.ReadyToApply, UpdateSessionId = session.Id,
                SummaryJson = RefreshTimeline.Write(new RefreshSummary(0, 0, 0, 2, 2, 0, 0, 0, 0, ["Centre panel"])),
            });
        foreach (var name in new[] { "Greetings", "Second Wind" })
        {
            var boulder = new Boulder { Name = name, WallId = wall.Id, CreatedByUserId = ownerId };
            db.AddRange(boulder, new BoulderHold { BoulderId = boulder.Id, HoldId = replaced.Id });
        }

        Hold Old(string name, double x) => new() { WallId = wall.Id, WallPanelId = live.Id, Generation = 1, Name = name, X = x, Y = 0.5, Radius = 0.04 };

        Hold Staged(double x) => new()
        {
            WallId = wall.Id, WallPanelId = staged.Id, Generation = 2, X = x, Y = 0.5, Radius = 0.04, IsAutoDetected = true, NeedsReview = true, Confidence = 0.8,
        };

        WallUpdateHoldDecision Kept(Hold old) =>
            new() { SessionId = session.Id, Kind = WallUpdateHoldDecisionKind.Carry, HoldId = old.Id, CarryKind = CarryKind.Carried };

        WallUpdateException Card(UpdateExceptionKind kind, Hold old, Guid? stagedHoldId) =>
            new() { SessionId = session.Id, Kind = kind, OldHoldId = old.Id, StagedHoldId = stagedHoldId, PanelId = staged.Id, X = old.X, Y = old.Y };
    }
}
