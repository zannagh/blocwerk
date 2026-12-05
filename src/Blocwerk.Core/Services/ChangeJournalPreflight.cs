// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// Looks at the target before a replay for what the per-row checks cannot see, because the package never names those
/// rows: holds of a re-photographed panel that the package does not carry (made on the target since the source's copy)
/// stay on the old generation, unlinked; boulders on such holds stay on them; a package that leaves the wall flagged for
/// a look-over brings no findings; placements were measured on the source's 3D model. Reads only.
/// </summary>
internal static class ChangeJournalPreflight
{
    /// <summary>The most ids one issue lists.</summary>
    public const int MaxIds = 50;

    /// <summary>The issues for <paramref name="package"/> on this database, as it is now.</summary>
    /// <param name="db">A context on the target.</param>
    /// <param name="package">The package.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The issues; empty when nothing is left behind.</returns>
    public static async Task<List<ChangeJournalPreflightIssue>> RunAsync(BlocwerkDbContext db, ChangeJournalPackage package, CancellationToken ct)
    {
        var facts = ChangeJournalPackageFacts.Read(package);
        var issues = new List<ChangeJournalPreflightIssue>();
        foreach (var wallId in facts.WallIds)
        {
            issues.AddRange(await OldGenerationAsync(db, facts, wallId, ct));
            if (facts.LeavesLookOverPending(wallId) == true)
            {
                issues.Add(new ChangeJournalPreflightIssue(
                    "look-over-without-findings", wallId,
                    "The package leaves the wall flagged for a look-over, but look-over findings are not carried: the wall would show a pending look-over with nothing in it. Finish the look-over on the source and export again (with wallId and since, so the look-over's batches come along).",
                    []));
            }

            if (await ModelIssueAsync(db, package, facts, wallId, ct) is { } model)
            {
                issues.Add(model);
            }
        }

        return issues;
    }

    private static async Task<List<ChangeJournalPreflightIssue>> OldGenerationAsync(
        BlocwerkDbContext db, ChangeJournalPackageFacts facts, Guid wallId, CancellationToken ct)
    {
        var issues = new List<ChangeJournalPreflightIssue>();
        var newPanels = facts.NewPanels(wallId);
        if (newPanels.Count == 0)
        {
            return issues;
        }

        var panels = (await db.WallPanels.AsNoTracking().Where(p => p.WallId == wallId).Select(p => new { p.Id, p.Col, p.Row, p.Generation }).ToListAsync(ct))
            .Where(p => newPanels.Any(n => n.Col == p.Col && n.Row == p.Row && p.Generation < n.Generation))
            .Select(p => p.Id)
            .ToList();

        // Holds without a panel are the legacy centre photo's: retired when the centre (0, 0) is photographed again.
        var centre = newPanels.Where(n => n is { Col: 0, Row: 0 }).Select(n => (int?)n.Generation).Max();
        var holds = await db.Holds.AsNoTracking()
            .Where(h => h.WallId == wallId
                && ((h.WallPanelId != null && panels.Contains(h.WallPanelId.Value)) || (centre != null && h.WallPanelId == null && h.Generation < centre)))
            .Select(h => h.Id).ToListAsync(ct);
        var unknown = holds.Where(id => !facts.Referenced.Contains(id)).OrderBy(id => id).ToList();
        if (unknown.Count > 0)
        {
            issues.Add(new ChangeJournalPreflightIssue(
                "hold-left-on-old-generation", wallId,
                $"{unknown.Count} holds of the re-photographed panels are not in the package (made here after the source's copy, or removed by the update without a trace): they stay on the old generation, without a link to the new one, and no longer show on the wall.",
                Ids(unknown)));
        }

        var boulders = await db.BoulderHolds.AsNoTracking()
            .Where(bh => holds.Contains(bh.HoldId) && !bh.Boulder.IsArchived && !bh.Boulder.IsHistoric)
            .Select(bh => new { bh.BoulderId, bh.HoldId, bh.Boulder.CreatedAt })
            .ToListAsync(ct);
        var left = boulders.Where(b => !facts.BoulderHoldKeys.Contains(Key(b.BoulderId, b.HoldId))).ToList();
        if (left.Count > 0)
        {
            var newer = left.Count(b => facts.FirstBatchAt is { } at && b.CreatedAt > at);
            issues.Add(new ChangeJournalPreflightIssue(
                "boulder-on-retired-hold", wallId,
                $"{left.Select(b => b.BoulderId).Distinct().Count()} boulders keep {left.Count} holds the package does not move to the new generation ({newer} of these boulders were made here after the package's first batch): they would point at holds that no longer show.",
                Ids(left.Select(b => b.BoulderId).Distinct().OrderBy(id => id).ToList())));
        }

        return issues;
    }

    private static async Task<ChangeJournalPreflightIssue?> ModelIssueAsync(
        BlocwerkDbContext db, ChangeJournalPackage package, ChangeJournalPackageFacts facts, Guid wallId, CancellationToken ct)
    {
        var target = await db.WallGeometryModels.AsNoTracking().Where(m => m.WallId == wallId && m.IsActive).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
        var placements = facts.PlacementWrites > 0 ? $" The package writes {facts.PlacementWrites} hold placements, which were measured on the source's model." : string.Empty;
        if (package.SourceActiveModelIds is null || !package.SourceActiveModelIds.TryGetValue(wallId, out var source))
        {
            return facts.PlacementWrites > 0
                ? new ChangeJournalPreflightIssue("active-model-unknown", wallId, "The package does not say which 3D model was active on the source." + placements, [])
                : null;
        }

        return source == target
            ? null
            : new ChangeJournalPreflightIssue(
                "active-model-differs", wallId,
                $"The wall's active 3D model here ({target?.ToString() ?? "none"}) is not the source's ({source?.ToString() ?? "none"})." + placements,
                []);
    }

    private static string Key(Guid boulderId, Guid holdId) =>
        JsonSerializer.Serialize(new Dictionary<string, object?> { [nameof(BoulderHold.BoulderId)] = boulderId, [nameof(BoulderHold.HoldId)] = holdId });

    private static List<string> Ids(IReadOnlyList<Guid> ids) => ids.Take(MaxIds).Select(id => id.ToString()).ToList();
}
