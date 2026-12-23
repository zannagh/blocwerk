// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public partial class WallService
{
    public async Task SetBorderPointsAsync(Guid wallId, List<ShapePoint> points)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.SetBorderPoints", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);

            var wall = await db.Walls.FirstOrDefaultAsync(w => w.Id == wallId);
            if (wall == null)
            {
                _logger.LogWarning("Wall {WallId} not found for setting border points by {UserId}", wallId, user.Id);
                throw new InvalidOperationException("Wall not found");
            }

            wall.BorderPoints = points;
            await db.SaveChangesAsync();
            _logger.LogInformation("Wall {WallId} border points set by {UserId}: {PointCount} point(s)", wallId, user.Id, points.Count);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// Builds the "this hold is still on the wall" test for <see cref="CleanOutsideBorderAsync"/>.
    /// Segments describe the wall in full when there are any, so a hold survives if it sits in any one
    /// of them; only a segment-less wall falls back to the border polygon. Returns <c>null</c> when the
    /// wall has neither — nothing may be deleted on a wall whose shape is unknown.
    /// </summary>
    private static Func<Hold, bool>? BuildInsideWallPredicate(Wall wall)
    {
        var segments = wall.Segments.ToList();
        if (segments.Count > 0)
        {
            return h => WallProjection.IsInsideAnySegment(h.X, h.Y, segments);
        }

        if (wall.BorderPoints == null || wall.BorderPoints.Count < 3)
        {
            return null;
        }

        var borderPolygon = wall.BorderPoints.Select(p => (p.Dx, p.Dy)).ToList();
        return h => IsPointInPolygon(h.X, h.Y, borderPolygon);
    }

    public async Task<int> CleanOutsideBorderAsync(Guid wallId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.CleanOutsideBorder", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);

            var wall = await db.Walls
                           .Include(w => w.Holds)
                           .Include(w => w.Segments)
                           .FirstOrDefaultAsync(w => w.Id == wallId);
            if (wall == null)
            {
                _logger.LogWarning("Wall {WallId} not found for clean outside border by {UserId}", wallId, user.Id);
                throw new InvalidOperationException("Wall not found");
            }

            if (BuildInsideWallPredicate(wall) is not { } isInside)
            {
                return 0;
            }

            var toRemove = wall.Holds
                .Where(h => h.Generation == wall.CurrentGeneration && !isInside(h))
                .ToList();

            // Memberships are LEFT ALONE deliberately, as in ClearAutoDetectedHoldsAsync: this deletes
            // every current-generation hold outside the border with no boulder filter at all, so
            // detaching would retire live boulders for a geometry clean-up. The loud Restrict FK
            // failure is the intended outcome — the user must move the border or the hold instead.
            await HoldDeletion.PrepareHoldsForDeleteAsync(
                db, toRemove.Select(h => h.Id).ToList(), HoldDeleteBoulderPolicy.LeaveUntouched);
            db.Holds.RemoveRange(toRemove);

            // A named batch, so this bulk delete is findable in the journal for a later revert.
            using (FeedScope.Begin(wallId, "hold-clean-outside-border"))
            using (_changeJournal?.BeginBatch("hold-clean-outside-border", ChangeJournalScopeKind.Wall, wallId))
            {
                await db.SaveChangesAsync();
            }

            _logger.LogInformation("Wall {WallId} cleaned outside border by {UserId}: {RemovedCount} hold(s) removed", wallId, user.Id, toRemove.Count);
            return toRemove.Count;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    private static bool IsPointInPolygon(double px, double py, List<(double X, double Y)> polygon) =>
        WallProjection.IsPointInPolygon(px, py, polygon);
}
