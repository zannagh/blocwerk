// <copyright file="HoldLinkLedger.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.HoldLinks;

/// <summary>
/// The links a wall update leaves on the wall, in the order it makes them: first the links the update's own decisions
/// make, then the wall's older links carried onto the new holds. A link that would give a hold a second link to one
/// photo (<see cref="HoldLinkClash"/>) is not made; the one already made stays and a <see cref="LinkClashCard"/> asks
/// about it. Two older links that already did that before the update are carried as they are: the update never makes
/// such a pair, and never removes one either.
/// </summary>
internal sealed class HoldLinkLedger(ICollection<LinkClashCard> cards)
{
    private readonly List<((Guid A, Guid B) Now, (Guid A, Guid B)? Was)> links = [];
    private readonly Dictionary<Guid, Guid> panelOf = [];

    /// <summary>Learns the panel photos of <paramref name="holdIds"/> (tracked rows first).</summary>
    /// <param name="db">The update's context.</param>
    /// <param name="holdIds">The holds.</param>
    /// <returns>A task.</returns>
    public async Task LearnPanelsAsync(BlocwerkDbContext db, IEnumerable<Guid> holdIds)
    {
        foreach (var (hold, panel) in await HoldLinkClash.PanelsAsync(db, holdIds.Where(id => !panelOf.ContainsKey(id))))
        {
            panelOf[hold] = panel;
        }
    }

    /// <summary>Records a link that stays without being asked about (one the update did not touch).</summary>
    /// <param name="link">The link.</param>
    public void Keep((Guid A, Guid B) link) => links.Add((link, link));

    /// <summary>
    /// Records <paramref name="now"/> unless it would give a hold a second link to one photo that it did not already
    /// have before the update; then a card about the link it clashes with is added instead.
    /// </summary>
    /// <param name="now">The link to make, as it will be stored.</param>
    /// <param name="was">The older link it re-states; null for a link the update's own decisions make.</param>
    /// <param name="kind">Its kind, for the card when it is left out.</param>
    /// <returns>True when the link may be made.</returns>
    public bool TryAdd((Guid A, Guid B) now, (Guid A, Guid B)? was, HoldLinkKind kind = HoldLinkKind.Same)
    {
        foreach (var made in links)
        {
            if (HoldLinkClash.Find([made.Now], panelOf, now.A, now.B) is null)
            {
                continue;
            }

            if (was is { } before && made.Was is { } madeBefore && HoldLinkClash.Find([madeBefore], panelOf, before.A, before.B) is not null)
            {
                continue;
            }

            var shared = now.A == made.Now.A || now.A == made.Now.B ? now.A : now.B;
            cards.Add(new LinkClashCard(made.Now, shared == now.A ? now.B : now.A, kind));
            return false;
        }

        links.Add((now, was));
        return true;
    }
}
