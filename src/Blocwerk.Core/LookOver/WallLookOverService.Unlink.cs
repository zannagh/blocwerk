// <copyright file="WallLookOverService.Unlink.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldLinks;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.LookOver;

/// <summary>"No, two holds" on an unsure link.</summary>
public sealed partial class WallLookOverService
{
    /// <summary>
    /// The link between the two holds goes; both holds stay as they are. When the update kept this link over another
    /// one it left out (<see cref="WallLookOverFinding.DroppedLinkHoldId"/>), that one is linked again. Saved with the
    /// answer, which holds the wall's hold-write lock (<see cref="ChangeAsync"/>).
    /// </summary>
    private static async Task UnlinkAsync(BlocwerkDbContext db, WallLookOverFinding finding, CancellationToken ct)
    {
        var (a, b) = (finding.HoldId, finding.OtherHoldId);
        var links = await db.HoldLinks
            .Where(l => l.WallId == finding.WallId && ((l.HoldAId == a && l.HoldBId == b) || (l.HoldAId == b && l.HoldBId == a)))
            .ToListAsync(ct);
        db.HoldLinks.RemoveRange(links);
        if (finding.DroppedLinkHoldId is { } dropped && a is { } holdA && b is { } holdB)
        {
            await RestoreDroppedLinkAsync(db, finding, dropped, holdA, holdB, ct);
        }
    }

    /// <summary>
    /// Links <paramref name="dropped"/> again to the card's hold it shared the dropped link with: the one on another
    /// photo than <paramref name="dropped"/>. Nothing happens when a hold is gone or the link would break the
    /// one-link-per-photo rule now. The link keeps its kind and is the answering person's.
    /// </summary>
    private static async Task RestoreDroppedLinkAsync(
        BlocwerkDbContext db, WallLookOverFinding finding, Guid dropped, Guid holdA, Guid holdB, CancellationToken ct)
    {
        var wallId = finding.WallId;
        var panelOf = await HoldLinkClash.PanelsAsync(db, [dropped, holdA, holdB], ct);
        if (!panelOf.TryGetValue(dropped, out var droppedPanel) || !panelOf.TryGetValue(holdA, out var panelA)
            || !panelOf.TryGetValue(holdB, out var panelB))
        {
            return;
        }

        var shared = panelA == droppedPanel ? holdB : holdA;
        if (panelOf[shared] == droppedPanel)
        {
            return;
        }

        var others = (await db.HoldLinks.AsNoTracking()
                .Where(l => l.WallId == wallId && !((l.HoldAId == holdA && l.HoldBId == holdB) || (l.HoldAId == holdB && l.HoldBId == holdA)))
                .Select(l => new { l.HoldAId, l.HoldBId })
                .ToListAsync(ct))
            .Select(l => (A: l.HoldAId, B: l.HoldBId))
            .ToList();
        if (others.Any(l => (l.A == shared && l.B == dropped) || (l.A == dropped && l.B == shared)))
        {
            return;
        }

        foreach (var (hold, panel) in await HoldLinkClash.PanelsAsync(db, others.SelectMany(l => new[] { l.A, l.B }), ct))
        {
            panelOf.TryAdd(hold, panel);
        }

        if (HoldLinkClash.Find(others, panelOf, shared, dropped) is null)
        {
            db.HoldLinks.Add(new HoldLink
            {
                WallId = wallId,
                HoldAId = shared,
                HoldBId = dropped,
                Kind = finding.DroppedLinkKind ?? HoldLinkKind.Same,
                CreatedByUserId = db.CurrentUserId,
            });
        }
    }
}
