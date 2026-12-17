// <copyright file="BoulderService.Moves.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldMoves;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>A hold of a boulder that moved when the panels were updated, as the boulder page lists it.</summary>
/// <param name="OldHoldId">The hold before (may be gone).</param>
/// <param name="NewHoldId">The hold after (may be gone).</param>
/// <param name="HoldName">The hold's name, when it has one.</param>
/// <param name="DistanceMm">How far it moved.</param>
/// <param name="Source">3D or photo estimate.</param>
/// <param name="Outcome">Kept on the boulder or removed from it.</param>
/// <param name="Text">Plain language, for example "moved 6 cm, kept".</param>
/// <param name="Type">The mark the boulder had on it.</param>
/// <param name="HoldColor">The hold's colour, when it has one (says which hold when it has no name).</param>
/// <param name="HoldKind">The kind of hold in words ("crimp", "jug"), when it is set.</param>
/// <param name="HoldSizeCm">Its longer side, cm, when it was measured (tells two holds of one colour apart).</param>
public sealed record BoulderMoveView(
    Guid? OldHoldId,
    Guid? NewHoldId,
    string? HoldName,
    double DistanceMm,
    HoldMoveSource Source,
    HoldMoveOutcome Outcome,
    string Text,
    HoldType Type,
    string? HoldColor = null,
    string? HoldKind = null,
    int? HoldSizeCm = null);

public partial class BoulderService
{
    /// <summary>
    /// The holds of this boulder that moved at the update that put it where it is now, while it still needs review:
    /// removed ones first, then replaced and not found again, then the farthest. Empty once the setter signed the boulder off or when nothing moved.
    /// </summary>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="shareToken">The wall's share token, for the read-only share view.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The moves.</returns>
    public async Task<IReadOnlyList<BoulderMoveView>> GetBoulderMovesAsync(
        Guid boulderId, string? shareToken = null, CancellationToken ct = default)
    {
        var isShare = !string.IsNullOrEmpty(shareToken);
        var viewerId = isShare ? Guid.Empty : await ResolveViewerIdAsync();
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        db.CurrentUserId = viewerId;
        var gated = isShare
            ? db.Boulders.Where(b => b.Id == boulderId).OnSharedWall(shareToken)
            : db.Boulders.Where(b => b.Id == boulderId && db.Walls.Any(w => w.Id == b.WallId));
        var rows = await (
            from b in gated
            where b.NeedsReview
            from m in db.BoulderHoldMoves
            where m.BoulderId == b.Id && m.ToGeneration == b.Generation
            select new
            {
                m.OldHoldId, m.NewHoldId, m.DistanceMm, m.Source, m.RotationDeg, m.Outcome, m.Type, m.RemeasuredDistanceMm, m.RemeasuredOutcome,
                OldName = m.OldHold == null ? null : m.OldHold.Name,
                NewName = m.NewHold == null ? null : m.NewHold.Name,
                OldColor = m.OldHold == null ? null : m.OldHold.Color,
                NewColor = m.NewHold == null ? null : m.NewHold.Color,
                Kind = m.NewHold != null ? m.NewHold.HandType : m.OldHold != null ? m.OldHold.HandType : null,
                WidthMm = m.NewHold != null ? m.NewHold.WidthMm : m.OldHold != null ? m.OldHold.WidthMm : null,
                HeightMm = m.NewHold != null ? m.NewHold.HeightMm : m.OldHold != null ? m.OldHold.HeightMm : null,
            })
            .AsNoTracking()
            .ToListAsync(ct);

        // A hold not found again that somebody saw is still there (the look-over's "Still there") is no reason any more.
        return rows
            .Where(r => !(r.Outcome == HoldMoveOutcome.NotFound && r.RemeasuredOutcome == HoldMoveOutcome.Stayed))
            .OrderByDescending(r => Rank(r.Outcome))
            .ThenByDescending(r => r.DistanceMm)
            .Select(r => new BoulderMoveView(
                r.OldHoldId, r.NewHoldId, r.NewName ?? r.OldName, r.DistanceMm, r.Source, r.Outcome,
                Text(r.DistanceMm, r.RotationDeg, r.Outcome, r.RemeasuredDistanceMm, r.RemeasuredOutcome), r.Type, r.NewColor ?? r.OldColor, r.Kind?.ToString().ToLowerInvariant(), SizeCm(r.WidthMm, r.HeightMm)))
            .ToList();
    }

    private static int? SizeCm(double? widthMm, double? heightMm) =>
        widthMm is null && heightMm is null ? null : Math.Max(1, (int)Math.Round(Math.Max(widthMm ?? 0, heightMm ?? 0) / 10));

    /// <summary>Removed first, then replaced and not found again, then the holds that only moved.</summary>
    private static int Rank(HoldMoveOutcome outcome) => outcome switch
    {
        HoldMoveOutcome.Removed => 3,
        HoldMoveOutcome.Replaced => 2,
        HoldMoveOutcome.NotFound => 1,
        _ => 0,
    };

    private static string Text(double mm, double? rotation, HoldMoveOutcome outcome, double? later, HoldMoveOutcome? laterOutcome)
    {
        var text = HoldMovePolicy.Describe(mm, rotation, outcome);
        if (later is not { } measured || laterOutcome is not { } verdict)
        {
            return text;
        }

        var cm = Math.Max(1, (int)Math.Round(measured / 10));
        var tail = verdict is HoldMoveOutcome.Removed or HoldMoveOutcome.Possible ? "farther than the limit, so check this hold" : "check this hold";
        return $"{text}. Measured again in 3D after the new holds were placed: {cm} cm, {tail}";
    }

    /// <summary>
    /// The memberships a boulder lost to a move, as marks at the generation they belonged to, so the "Then" view still
    /// draws the hold where it was.
    /// </summary>
    private static async Task<List<(Guid HoldId, HoldType Type, HoldUsage Usage, int OwnGeneration)>> LoadRemovedMovesAsync(
        BlocwerkDbContext db, IQueryable<Entities.Boulder> gated, CancellationToken ct)
    {
        var rows = await (
            from b in gated
            from m in db.BoulderHoldMoves
            where m.BoulderId == b.Id && m.Outcome == HoldMoveOutcome.Removed && m.OldHoldId != null
            select new { HoldId = m.OldHoldId!.Value, m.Type, m.Usage, m.FromGeneration })
            .AsNoTracking()
            .ToListAsync(ct);
        return rows.Select(r => (r.HoldId, r.Type, r.Usage, r.FromGeneration)).ToList();
    }
}
