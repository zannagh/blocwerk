// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Browser.Seed;

/// <summary>Ivo's wall with an update that has got to the review of the recognised outlines: three new holds, none looked at.</summary>
internal static class SeedOutlineReview
{
    // Fixed, so that a spec can open this update's step-by-step review by its address (tests/outline-adjust.spec.mjs).
    private static readonly Guid SessionId = new("5e2d9b61-3c47-4f0a-8b1e-6a90c4d7f215");

    public static void Add(BlocwerkDbContext db, Wall wall, Guid ownerId)
    {
        var live = db.WallPanels.Local.Single(p => p.WallId == wall.Id);
        (wall.CurrentGeneration, live.Generation, wall.Photo, wall.PhotoContentType) = (1, 1, live.Photo, live.PhotoContentType);
        var staged = new WallPanel { WallId = wall.Id, Generation = 2, StagedPhoto = SeedImages.Jpeg(2048, 1024, 191), StagedPhotoContentType = "image/jpeg" };
        db.AddRange(staged, new WallUpdateSession
        {
            Id = SessionId, WallId = wall.Id, StagedGeneration = 2, CreatedByUserId = ownerId, Status = WallUpdateSessionStatus.Open,
            Phase = WallUpdatePhase.ShapeReview, ShapeStatus = ShapeRecognitionStatus.Completed, ShapeTotal = 3, ShapeDone = 3,
            ShapeStartedAt = DateTimeOffset.UtcNow.AddMinutes(-5), ShapeFinishedAt = DateTimeOffset.UtcNow.AddMinutes(-4),
        });
        for (var i = 0; i < 3; i++)
        {
            AddOutlinedHold(db, staged, 0.25 + (0.25 * i), 0.5 + (0.15 * i));
        }
    }

    private static void AddOutlinedHold(BlocwerkDbContext db, WallPanel panel, double x, double confidence)
    {
        var hold = new Hold
        {
            WallId = panel.WallId, WallPanelId = panel.Id, Generation = 2, X = x, Y = 0.5, Radius = 0.04, IsAutoDetected = true, NeedsReview = true,
            Confidence = 0.8,
        };

        // Six corners; the photo is twice as wide as it is high.
        var outline = Enumerable.Range(0, 6).Select(i => i * Math.PI / 3)
            .Select(a => new ShapePoint { Dx = 0.035 * Math.Cos(a), Dy = 0.06 * Math.Sin(a) }).ToList();
        db.AddRange(hold, new WallUpdateShapeProposal
        {
            SessionId = SessionId, HoldId = hold.Id, PanelId = panel.Id, Reason = ShapeProposalReason.New, Method = HoldOutlineMethod.Contour,
            Confidence = confidence, AnchorX = x, AnchorY = 0.5, ImageWidth = 2048, ImageHeight = 1024, ShapeJson = ShapeJson.Write(outline),
        });
    }
}
