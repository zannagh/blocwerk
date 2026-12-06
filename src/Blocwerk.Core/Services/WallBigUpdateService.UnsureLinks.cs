// <copyright file="WallBigUpdateService.UnsureLinks.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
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
    /// carry kept over a clashing older one (<paramref name="clashKept"/>) is asked about the same way, once.
    /// </summary>
    /// <param name="db">The promote's context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="confirmation">The decisions the promote applied.</param>
    /// <param name="clashKept">The links this update made that an older link clashed with, centre hold first.</param>
    /// <returns>The findings, not added to the context yet.</returns>
    internal static List<WallLookOverFinding> UnsureLinkFindings(
        BlocwerkDbContext db, Guid wallId, BigUpdateConfirmation confirmation, IReadOnlyCollection<(Guid A, Guid B)> clashKept)
    {
        var added = db.HoldLinks.Local
            .Where(l => l.WallId == wallId && db.Entry(l).State == EntityState.Added)
            .Select(l => (l.HoldAId, l.HoldBId))
            .ToHashSet();
        var holds = db.Holds.Local.Where(h => h.WallId == wallId).GroupBy(h => h.Id).ToDictionary(g => g.Key, g => g.First());
        var findings = new List<WallLookOverFinding>();
        var asked = new HashSet<(Guid, Guid)>();
        foreach (var set in confirmation.Neighbours)
        {
            foreach (var link in set.Links.Where(l => l.Unsure && added.Contains((l.NeighborHoldId, l.NewHoldId))))
            {
                if (holds.TryGetValue(link.NewHoldId, out var hold) && asked.Add((link.NeighborHoldId, link.NewHoldId)))
                {
                    findings.Add(Finding(hold, link.NeighborHoldId, set.PanelId));
                }
            }
        }

        foreach (var (centre, neighbour) in clashKept.Where(l => added.Contains(l)))
        {
            if (holds.TryGetValue(neighbour, out var hold) && hold.WallPanelId is { } panel && asked.Add((centre, neighbour)))
            {
                findings.Add(Finding(hold, centre, panel));
            }
        }

        return findings;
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
