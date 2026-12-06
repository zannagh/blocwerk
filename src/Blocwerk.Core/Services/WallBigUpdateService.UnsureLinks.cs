// <copyright file="WallBigUpdateService.UnsureLinks.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldLinks;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// The links a full revision made without being sure (<see cref="ConfirmedLink.Unsure"/>): each one this promote
/// actually created becomes a look-over finding that asks whether it is the same hold on both photos.
/// </summary>
public partial class WallBigUpdateService
{
    /// <summary>
    /// One <see cref="LookOverFindingKind.UnsureLink"/> finding per unsure link the promote added (read from the change
    /// tracker before it saves): about the neighbour panel's hold, with the centre hold as the other one. A link the
    /// update kept over one it left out (<paramref name="clashes"/>) is asked about the same way, once, and its card
    /// remembers the hold of the dropped link, so "two holds" links that one again.
    /// </summary>
    /// <param name="db">The promote's context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="confirmation">The decisions the promote applied.</param>
    /// <param name="clashes">The links this update kept over a clashing one.</param>
    /// <returns>The findings, not added to the context yet.</returns>
    internal static List<WallLookOverFinding> UnsureLinkFindings(
        BlocwerkDbContext db, Guid wallId, BigUpdateConfirmation confirmation, IReadOnlyCollection<LinkClashCard> clashes)
    {
        var added = db.HoldLinks.Local
            .Where(l => l.WallId == wallId && db.Entry(l).State == EntityState.Added)
            .Select(l => (l.HoldAId, l.HoldBId))
            .ToHashSet();
        var holds = db.Holds.Local.Where(h => h.WallId == wallId).GroupBy(h => h.Id).ToDictionary(g => g.Key, g => g.First());
        var asked = new Dictionary<(Guid, Guid), WallLookOverFinding>();
        foreach (var set in confirmation.Neighbours)
        {
            foreach (var link in set.Links.Where(l => l.Unsure && added.Contains((l.NeighborHoldId, l.NewHoldId))))
            {
                if (holds.TryGetValue(link.NewHoldId, out var hold))
                {
                    asked.TryAdd((link.NeighborHoldId, link.NewHoldId), Finding(hold, link.NeighborHoldId, set.PanelId));
                }
            }
        }

        foreach (var clash in clashes)
        {
            if (asked.TryGetValue(clash.Kept, out var finding) || ClashFinding(holds, clash) is not { } made)
            {
                if (finding is { DroppedLinkHoldId: null })
                {
                    (finding.DroppedLinkHoldId, finding.DroppedLinkKind) = (clash.DroppedHoldId, clash.DroppedKind);
                }

                continue;
            }

            asked[clash.Kept] = made;
        }

        return asked.Values.ToList();
    }

    /// <summary>
    /// The card about a kept link, on whichever end has a panel photo (the second first). Both ends are tracked: the
    /// look-over step loads them before this runs (<see cref="LoadClashHoldsAsync"/>). Null only when neither end has a
    /// panel, and then the two links could not have clashed.
    /// </summary>
    private static WallLookOverFinding? ClashFinding(Dictionary<Guid, Hold> holds, LinkClashCard clash)
    {
        foreach (var (end, other) in new[] { (clash.Kept.B, clash.Kept.A), (clash.Kept.A, clash.Kept.B) })
        {
            if (holds.TryGetValue(end, out var hold) && hold.WallPanelId is { } panel)
            {
                var finding = Finding(hold, other, panel);
                (finding.DroppedLinkHoldId, finding.DroppedLinkKind) = (clash.DroppedHoldId, clash.DroppedKind);
                return finding;
            }
        }

        return null;
    }

    /// <summary>Tracks both ends of every kept link, so a card can be made about each (a hold outside the update is not tracked yet).</summary>
    /// <param name="db">The promote's context.</param>
    /// <param name="clashes">The links this update kept over a clashing one.</param>
    /// <returns>A task.</returns>
    internal static async Task LoadClashHoldsAsync(BlocwerkDbContext db, IReadOnlyCollection<LinkClashCard> clashes)
    {
        var tracked = db.Holds.Local.Select(h => h.Id).ToHashSet();
        var missing = clashes.SelectMany(c => new[] { c.Kept.A, c.Kept.B }).Where(id => !tracked.Contains(id)).Distinct().ToList();
        if (missing.Count > 0)
        {
            await db.Holds.Where(h => missing.Contains(h.Id)).LoadAsync();
        }
    }

    private static WallLookOverFinding Finding(Hold hold, Guid other, Guid panelId) => new()
    {
        Kind = LookOverFindingKind.UnsureLink,
        HoldId = hold.Id,
        OtherHoldId = other,
        PanelId = panelId,
        X = hold.X,
        Y = hold.Y,
        Radius = hold.Radius,
        ShapePoints = hold.ShapePoints?.Select(p => new ShapePoint { Dx = p.Dx, Dy = p.Dy }).ToList(),
    };
}
