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
/// proof, or the detector would learn its own mistakes. The holds get new ids: the labels go into bundles that leave this
/// server, and nobody may find the wall by them.
/// </summary>
internal static class TrainingWallHolds
{
    /// <summary>
    /// Look-over answers from before this never count. Until then one tap for many findings gave each its own time, so
    /// nobody can tell such an answer from one that was looked at; a hold too many to check is the smaller mistake.
    /// </summary>
    public static readonly DateTimeOffset AnswersCountFrom = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);

    public static async Task<TrainingLabels> DraftAsync(
        BlocwerkDbContext db, Guid wallId, int generation, List<Guid> livePanels, Guid panelId, CancellationToken ct)
    {
        var holds = await LiveWallHolds.Query(db, wallId, generation, livePanels).AsNoTracking()
            .Where(h => h.WallPanelId == panelId && !h.IsVirtual)
            .OrderBy(h => h.Id)
            .ToListAsync(ct);
        var ids = holds.ToDictionary(h => h.Id, _ => Guid.NewGuid());
        var carried = (await db.HoldGenerationLinks.AsNoTracking()
            .Where(l => l.WallId == wallId && l.NewHoldId != null)
            .Select(l => l.NewHoldId!.Value).ToListAsync(ct)).ToHashSet();
        var answers = await AnswersAsync(db, wallId, ct);
        var answered = answers.Select(Confirmed).ToHashSet();
        return new TrainingLabels
        {
            Holds = [.. holds.Select(h => Label(h, ids, Vouched(h, carried, answered)))],
            NotHolds = [.. answers
                .Where(f => f is { Kind: LookOverFindingKind.DiscardedDetection, Answer: LookOverAnswer.Settle } && f.PanelId == panelId)
                .Select(Spot)],
        };
    }

    /// <summary>
    /// The answers given one by one, since <see cref="AnswersCountFrom"/>. One tap that settled many findings carries the same time on all of them
    /// (<see cref="WallLookOverService.SettleAllAsync"/>), and says of no single spot that somebody looked at it.
    /// </summary>
    private static async Task<List<WallLookOverFinding>> AnswersAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var settled = await db.WallLookOverFindings.AsNoTracking()
            .Where(f => f.WallId == wallId && f.Status == LookOverFindingStatus.Settled && f.Answer != null)
            .ToListAsync(ct);
        return [.. settled.GroupBy(f => f.AnsweredAt).Where(g => g.Key >= AnswersCountFrom && g.Count() == 1).SelectMany(g => g)];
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
    private static TrainingHold Label(Hold hold, Dictionary<Guid, Guid> ids, bool vouched) => TrainingHoldMapper.ToLabel(hold, null) with
    {
        Id = ids[hold.Id],
        Name = null,
        StackedOnId = hold.StackedOnHoldId is { } on && ids.TryGetValue(on, out var under) ? under : null,
        Confidence = hold.IsAutoDetected ? hold.Confidence : 0,
        Vouched = vouched,
        FromWall = true,
    };

    private static TrainingHold Spot(WallLookOverFinding finding) =>
        TrainingHoldMapper.ToLabel(DiscardedDetections.AsHold(finding), null) with { Id = Guid.NewGuid() };
}
