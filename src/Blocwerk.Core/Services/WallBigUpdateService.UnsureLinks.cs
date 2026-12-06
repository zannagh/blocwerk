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
                if (finding is not null)
                {
                    finding.DroppedLinkHoldId ??= clash.DroppedHoldId;
                }

                continue;
            }

            asked[clash.Kept] = made;
        }

        return asked.Values.ToList();
    }

    /// <summary>The card about a kept link: on whichever end the promote tracks (the second first), null when neither.</summary>
    private static WallLookOverFinding? ClashFinding(Dictionary<Guid, Hold> holds, LinkClashCard clash)
    {
        var other = clash.Kept.A;
        if (!holds.TryGetValue(clash.Kept.B, out var hold) && holds.TryGetValue(clash.Kept.A, out hold))
        {
            other = clash.Kept.B;
        }

        if (hold?.WallPanelId is not { } panel)
        {
            return null;
        }

        var finding = Finding(hold, other, panel);
        finding.DroppedLinkHoldId = clash.DroppedHoldId;
        return finding;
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
