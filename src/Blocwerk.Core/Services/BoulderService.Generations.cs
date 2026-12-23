// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

public partial class BoulderService
{
    public async Task<int?> GetHistoricGenerationAsync(
        Guid boulderId, string? shareToken = null, CancellationToken ct = default)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.GetHistoricGeneration");
        try
        {
            var isShare = !string.IsNullOrEmpty(shareToken);

            // The share path never resolves a viewer: Guid.Empty opens the membership half of the
            // wall filter and the share token below is the whole gate, mirroring
            // GetBoulderByShareTokenAsync. Only the normal path resolves a viewer (and still
            // tolerates an anonymous kiosk, which ResolveViewerIdAsync maps to Guid.Empty).
            var viewerId = isShare ? Guid.Empty : await ResolveViewerIdAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
            db.CurrentUserId = viewerId;

            // Neither the share arm nor the anonymous kiosk (Guid.Empty) answers for a draft, as in GetBoulderAsync.
            var gated = isShare
                ? db.Boulders.Where(b => b.Id == boulderId).OnSharedWall(shareToken)

                // Same reach-through as GetBoulderAsync: Boulder carries no filter of its own, so the
                // wall read is what puts this under membership (and the kiosk wall gate).
                : db.Boulders.Where(b => b.Id == boulderId && db.Walls.Any(w => w.Id == b.WallId)
                    && (viewerId != Guid.Empty || !b.IsDraft));

            // One round trip: per boulder hold, its own generation and the generation of each ancestor
            // pointing at it (null when it has none), plus the wall's current generation to compare
            // against. Written as a LEFT JOIN rather than a per-row subquery because the latter needs
            // APPLY, which SQLite — what the tests run on — cannot translate.
            var rows = await (
                from b in gated
                from bh in b.BoulderHolds
                join link in db.HoldGenerationLinks on bh.HoldId equals link.NewHoldId into links
                from link in links.DefaultIfEmpty()
                select new
                {
                    b.Wall.CurrentGeneration,
                    OwnGeneration = bh.Hold.Generation,
                    AncestorGeneration = (int?)link.FromGeneration,
                })
                .ToListAsync(ct);

            if (rows.Count == 0)
            {
                return null;
            }

            // A hold carried into the current generation is a NEW row at that generation, so its own
            // generation says nothing about the change that flagged the boulder — its ancestor's does.
            // Prefer the ancestor's generation wherever there is one; the boulder is offered at the
            // MAX of those, i.e. the newest state that still predates today's wall.
            var resolved = rows.Max(r => r.AncestorGeneration ?? r.OwnGeneration);
            return resolved < rows[0].CurrentGeneration ? resolved : null;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<BoulderHoldAtGeneration>?> GetBoulderHoldsAtGenerationAsync(
        Guid boulderId, int generation, string? shareToken = null, CancellationToken ct = default)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.GetHoldsAtGeneration");
        try
        {
            var isShare = !string.IsNullOrEmpty(shareToken);

            // Same gate as GetHistoricGenerationAsync: the share path never resolves a viewer, the
            // token IS the gate; the normal path goes through membership (and the kiosk wall gate).
            var viewerId = isShare ? Guid.Empty : await ResolveViewerIdAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
            db.CurrentUserId = viewerId;

            // The share arm carries the SAME !IsDraft filter as GetBoulderByShareTokenAsync. Without
            // it a share-token holder who guessed an unpublished boulder's id could read that draft's
            // hold geometry here, which no other read on the share path lets them do.
            var gated = isShare
                ? db.Boulders.Where(b => b.Id == boulderId).OnSharedWall(shareToken)
                : db.Boulders.Where(b => b.Id == boulderId && db.Walls.Any(w => w.Id == b.WallId)
                    && (viewerId != Guid.Empty || !b.IsDraft));

            var wallId = await gated.Select(b => (Guid?)b.WallId).FirstOrDefaultAsync(ct);
            if (wallId is not { } wall)
            {
                // Not readable at all — distinct from a boulder that simply had no holds back then.
                return null;
            }

            var marks = await LoadBoulderMarksAsync(gated, ct);

            // Holds a move took off the boulder still belong to its history: the Then view draws them where they were.
            marks.AddRange((await LoadRemovedMovesAsync(db, gated, ct)).Where(m => marks.All(x => x.HoldId != m.HoldId)));
            if (marks.Count == 0)
            {
                return [];
            }

            var predecessor = await LoadPredecessorMapAsync(db, wall, generation, ct);
            var olderMarks = marks.Where(m => m.OwnGeneration < generation).Select(m => m.HoldId).ToList();
            var liveOlder = await LoadLiveAtGenerationAsync(db, wall, olderMarks, generation, ct);
            var mapped = WalkBackToGeneration(marks, predecessor, generation, liveOlder);
            if (mapped.Count == 0)
            {
                return [];
            }

            return await LoadMappedHoldsAsync(db, wall, generation, mapped, ct);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// Reads the hold rows the walk resolved to and pairs each with the boulder's mark for it. The
    /// generation filter is kept on the read so a mapped id that is somehow newer than that generation
    /// drops out rather than drawing a row from the wrong one (an older row is a hold carried past it).
    /// </summary>
    private static async Task<List<BoulderHoldAtGeneration>> LoadMappedHoldsAsync(
        BlocwerkDbContext db,
        Guid wallId,
        int generation,
        Dictionary<Guid, MappedMark> mapped,
        CancellationToken ct)
    {
        var ids = mapped.Keys.ToList();
        var holds = await db.Holds
            .AsNoTracking()
            .Where(hold => hold.WallId == wallId && ids.Contains(hold.Id) && hold.Generation <= generation)
            .ToListAsync(ct);

        return holds
            .Select(hold => new BoulderHoldAtGeneration(hold, mapped[hold.Id].Type, mapped[hold.Id].Usage)
            {
                // Every one of the boulder's holds that landed on this row, so the caller can tell a
                // hold that genuinely failed to translate from several that converged here.
                SourceHoldIds = mapped[hold.Id].SourceHoldIds,
            })
            .ToList();
    }

    /// <summary>
    /// The wall's hold lineage in force after <paramref name="generation"/>, reduced to ONE backward
    /// step per hold: successor id -&gt; (predecessor id, the generation that predecessor lived at).
    /// </summary>
    /// <remarks>
    /// One round trip, walked in memory: neither provider we run on translates a recursive CTE here
    /// portably, and a wall's link count is in the low thousands. FromGeneration is read off the LINK
    /// rather than off the predecessor hold so the chain still walks through a tombstoned predecessor
    /// (OldHoldId nulled by HoldDeletion).
    /// <para>
    /// A single row can have SEVERAL ancestors — two older holds recorded as becoming one — and only
    /// one backward step can be taken, so the pick is made EXPLICITLY here instead of being left to
    /// the database's result order: that order is unspecified for this query, and letting it decide
    /// meant the historic view could move a boulder onto a different hold between two identical
    /// reads. Tie-break, in order: the latest recorded link first (the closest predecessor in time,
    /// so the walk never jumps over a generation that also has a row for this hold), then the
    /// smallest predecessor id — arbitrary, but identical on every read, machine and provider.
    /// </para>
    /// </remarks>
    private static async Task<Dictionary<Guid, (Guid OldId, int FromGeneration)>> LoadPredecessorMapAsync(
        BlocwerkDbContext db,
        Guid wallId,
        int generation,
        CancellationToken ct)
    {
        var steps = await db.HoldGenerationLinks
            .AsNoTracking()
            .Where(l => l.WallId == wallId
                && l.NewHoldId != null
                && l.OldHoldId != null

                // Every link still in force after the target: one that starts before it too, since a hold
                // on a panel a subset update skipped is carried straight from its own generation (2 -> 4)
                // and was live at every generation in between.
                && l.ToGeneration > generation)
            .Select(l => new { NewId = l.NewHoldId!.Value, OldId = l.OldHoldId!.Value, l.FromGeneration })
            .ToListAsync(ct);

        return steps
            .GroupBy(s => s.NewId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var pick = g.OrderByDescending(s => s.FromGeneration).ThenBy(s => s.OldId).First();
                    return (pick.OldId, pick.FromGeneration);
                });
    }

    /// <summary>
    /// Walks each of the boulder's marked holds back along <paramref name="predecessor"/> until it
    /// sits at <paramref name="generation"/> (or at an older row a link carried past it), and returns the
    /// boulder's marks keyed by the hold id live AT that generation. A hold already there maps to itself; one whose chain runs out before the
    /// target did not exist then and drops out.
    /// </summary>
    /// <remarks>
    /// Several of the boulder's holds can converge on ONE row at the target generation (that row was
    /// later recorded as becoming each of them), so the convergence has to be resolved down to a
    /// single mark. <paramref name="marks"/> is SORTED first rather than resolved in arrival order:
    /// the caller's rows come back in whatever order the provider chose, and first-wins over an
    /// unordered list is not reproducible. The order is the most prominent mark first (Top &gt; Start
    /// &gt; Normal, so the old row is drawn as the start or top it became), then the lower
    /// <see cref="HoldUsage"/>, then the smallest hold id — the last two are arbitrary, but stable.
    /// </remarks>
    private static Dictionary<Guid, MappedMark> WalkBackToGeneration(
        IReadOnlyList<(Guid HoldId, HoldType Type, HoldUsage Usage, int OwnGeneration)> marks,
        IReadOnlyDictionary<Guid, (Guid OldId, int FromGeneration)> predecessor,
        int generation,
        IReadOnlySet<Guid> liveOlderMarks)
    {
        var mapped = new Dictionary<Guid, MappedMark>();
        var sources = new Dictionary<Guid, List<Guid>>();
        var ordered = marks
            .OrderByDescending(m => m.Type)
            .ThenBy(m => m.Usage)
            .ThenBy(m => m.HoldId);

        foreach (var mark in ordered)
        {
            var cursor = mark.HoldId;
            var cursorGeneration = mark.OwnGeneration;
            while (cursorGeneration > generation
                && predecessor.TryGetValue(cursor, out var step)

                // Each hop must move strictly back in time: a malformed link (or a cycle) would
                // otherwise spin here forever on a page load.
                && step.FromGeneration < cursorGeneration)
            {
                cursor = step.OldId;
                cursorGeneration = step.FromGeneration;
            }

            // A row at the target is the hold then. A row OLDER than the target counts when a link led
            // here (that link reaches past the target, so the row was still live at it: a panel the update
            // before skipped), or when the boulder's own row was still live then (its panel not yet re-shot).
            if (cursorGeneration > generation
                || (cursorGeneration < generation && cursor == mark.HoldId && !liveOlderMarks.Contains(cursor)))
            {
                continue;
            }

            // The marks are pre-sorted, so the first one to reach a row is already the winner. A
            // later mark reaching the same row is a CONVERGENCE, not a failure: it is recorded as a
            // second source so the caller does not count it as a hold with no match.
            if (!sources.TryGetValue(cursor, out var reached))
            {
                reached = [];
                sources[cursor] = reached;
                mapped[cursor] = new MappedMark(mark.Type, mark.Usage, reached);
            }

            reached.Add(mark.HoldId);
        }

        return mapped;
    }
}
