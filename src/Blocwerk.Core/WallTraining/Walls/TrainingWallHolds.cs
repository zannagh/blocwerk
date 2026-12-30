// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.LookOver;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining.Walls;

/// <summary>
/// The first draft of a panel photo: its live holds without the virtual ones, each marked with whether a person vouched
/// for it on this photo, and the detections somebody answered "not a hold". An automatic hold nobody touched is not
/// proof, or the detector would learn its own mistakes.
/// </summary>
internal static class TrainingWallHolds
{
    public static async Task<TrainingLabels> DraftAsync(
        BlocwerkDbContext db, Guid wallId, int generation, List<Guid> livePanels, Guid panelId, CancellationToken ct)
    {
        var holds = await LiveWallHolds.Query(db, wallId, generation, livePanels).AsNoTracking()
            .Where(h => h.WallPanelId == panelId && !h.IsVirtual)
            .OrderBy(h => h.Id)
            .ToListAsync(ct);
        var ids = holds.Select(h => h.Id).ToHashSet();
        var carried = (await db.HoldGenerationLinks.AsNoTracking()
            .Where(l => l.WallId == wallId && l.NewHoldId != null)
            .Select(l => l.NewHoldId!.Value).ToListAsync(ct)).ToHashSet();
        var answers = await db.WallLookOverFindings.AsNoTracking()
            .Where(f => f.WallId == wallId && f.Status == LookOverFindingStatus.Settled && f.Answer != null)
            .ToListAsync(ct);
        var answered = answers.Select(Confirmed).ToHashSet();
        return new TrainingLabels
        {
            Holds = [.. holds.Select(h => Label(h, ids, Vouched(h, carried, answered)))],
            NotHolds = [.. answers
                .Where(f => f is { Kind: LookOverFindingKind.DiscardedDetection, Answer: LookOverAnswer.Settle } && f.PanelId == panelId)
                .Select(Spot)],
        };
    }

    /// <summary>The hold an answer says is really there; one that is gone since is no live hold and counts for nothing.</summary>
    private static Guid? Confirmed(WallLookOverFinding finding) =>
        finding.Answer is LookOverAnswer.UseNewHold or LookOverAnswer.Reassign ? finding.OtherHoldId : finding.HoldId;

    /// <summary>
    /// Added by a person on this very photo, or answered in the look-over. A hand-placed hold an update carried here was
    /// placed on an older photo, and one kept without being found again is not confirmed.
    /// </summary>
    private static bool Vouched(Hold hold, HashSet<Guid> carried, HashSet<Guid?> answered) =>
        hold.KeptUnconfirmedGeneration is null
        && (answered.Contains(hold.Id) || (!hold.IsAutoDetected && hold.AlignmentSourceHoldId is null && !carried.Contains(hold.Id)));

    // Without its name: people name holds after all sorts of things, and training has no use for it.
    private static TrainingHold Label(Hold hold, HashSet<Guid> onPanel, bool vouched) => TrainingHoldMapper.ToLabel(hold, null) with
    {
        Name = null,
        StackedOnId = hold.StackedOnHoldId is { } on && onPanel.Contains(on) ? on : null,
        Confidence = hold.IsAutoDetected ? hold.Confidence : 0,
        Vouched = vouched,
    };

    private static TrainingHold Spot(WallLookOverFinding finding) =>
        TrainingHoldMapper.ToLabel(DiscardedDetections.AsHold(finding), null) with { Id = finding.Id };
}
