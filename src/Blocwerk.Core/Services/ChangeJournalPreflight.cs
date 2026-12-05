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

            if (await CoverageIssueAsync(db, facts, wallId, ct) is { } coverage)
            {
                issues.Add(coverage);
            }

            if (await TokenIssueAsync(db, facts, wallId, ct) is { } token)
            {
                issues.Add(token);
            }
        }

        return issues;
    }

    private static async Task<List<ChangeJournalPreflightIssue>> OldGenerationAsync(
        BlocwerkDbContext db, ChangeJournalPackageFacts facts, Guid wallId, CancellationToken ct)
    {
        var issues = new List<ChangeJournalPreflightIssue>();
        var newPanels = facts.NewPanels(wallId);
        if (newPanels.Count == 0 || facts.Generations(wallId) is not { } generations)
        {
            return issues;
        }

        // Only what the package retires: at each re-photographed position the panel that is live when it starts (the newest
        // with a photo up to the generation it replaces). Older panel rows are history already and stay as they are.
        var replaced = generations.Before;
        var panels = (await db.WallPanels.AsNoTracking()
                .Where(p => p.WallId == wallId && p.Photo != null && p.Generation <= replaced)
                .Select(p => new { p.Id, p.Col, p.Row, p.Generation })
                .ToListAsync(ct))
            .Where(p => newPanels.Any(n => n.Col == p.Col && n.Row == p.Row))
            .GroupBy(p => (p.Col, p.Row))
            .Select(g => g.OrderByDescending(p => p.Generation).ThenBy(p => p.Id).First().Id)
            .ToList();

        // Holds without a panel are the legacy centre photo's: those of the replaced generation retire with the centre.
        var centre = newPanels.Any(n => n is { Col: 0, Row: 0 });
        var holds = await db.Holds.AsNoTracking()
            .Where(h => h.WallId == wallId
                && ((h.WallPanelId != null && panels.Contains(h.WallPanelId.Value)) || (centre && h.WallPanelId == null && h.Generation == replaced)))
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

    /// <summary>
    /// The package must start where the wall is here: a wall at another generation than the one the package replaces (and
    /// not already at its result) has updates the package does not cover, or lacks ones it builds on.
    /// </summary>
    private static async Task<ChangeJournalPreflightIssue?> CoverageIssueAsync(
        BlocwerkDbContext db, ChangeJournalPackageFacts facts, Guid wallId, CancellationToken ct)
    {
        if (facts.Generations(wallId) is not { } generations)
        {
            return null;
        }

        var here = await db.Walls.IgnoreQueryFilters().AsNoTracking().Where(w => w.Id == wallId).Select(w => (int?)w.CurrentGeneration).FirstOrDefaultAsync(ct);
        return here is null || here == generations.Before || here == generations.After
            ? null
            : new ChangeJournalPreflightIssue(
                "batches-not-covered", wallId,
                $"The package takes the wall from generation {generations.Before} to {generations.After}, but it is at generation {here} here: updates between them are not in the package. Export again from the target's generation, or bring the target there first.",
                []);
    }

    /// <summary>
    /// The test server is anonymised (share and join tokens cleared): a package row that writes a token the target holds
    /// otherwise conflicts, which refuses the replay. Named with its cause, since a scan update never touches the tokens.
    /// </summary>
    private static async Task<ChangeJournalPreflightIssue?> TokenIssueAsync(
        BlocwerkDbContext db, ChangeJournalPackageFacts facts, Guid wallId, CancellationToken ct)
    {
        var tokens = await db.Walls.IgnoreQueryFilters().AsNoTracking().Where(w => w.Id == wallId).Select(w => new { w.ShareToken, w.JoinToken }).FirstOrDefaultAsync(ct);
        if (tokens is null)
        {
            return null;
        }

        var share = facts.WallColumnBefore(wallId, nameof(Wall.ShareToken));
        var join = facts.WallColumnBefore(wallId, nameof(Wall.JoinToken));
        var differs = (share.Writes && share.Before != tokens.ShareToken) || (join.Writes && join.Before != tokens.JoinToken);
        return differs
            ? new ChangeJournalPreflightIssue(
                "wall-token-difference", wallId,
                "The package changes the wall's share or join token, and the token here is not the one it started from (the source is anonymised: tokens cleared), so that Wall row conflicts and the replay is refused. Stop; do not use force (it would skip the whole Wall row, its generation included). Find out why the package touches the tokens, then start over from a fresh refresh.",
                [])
            : null;
    }

    private static string Key(Guid boulderId, Guid holdId) =>
        JsonSerializer.Serialize(new Dictionary<string, object?> { [nameof(BoulderHold.BoulderId)] = boulderId, [nameof(BoulderHold.HoldId)] = holdId });

    private static List<string> Ids(IReadOnlyList<Guid> ids) => ids.Take(MaxIds).Select(id => id.ToString()).ToList();
}
