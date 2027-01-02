// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallUndo;

/// <summary>Reads a <see cref="WallState"/> from the database.</summary>
internal static class WallStateReader
{
    public static async Task<WallState> ReadAsync(BlocwerkDbContext db, Guid wallId, IReadOnlyList<Guid> panels, CancellationToken ct = default)
    {
        var marks = (await db.BoulderHolds.AsNoTracking().Where(bh => bh.Boulder.WallId == wallId).ToListAsync(ct))
            .ToLookup(bh => bh.BoulderId, bh => new MarkState(bh.HoldId, bh.Type, bh.Usage));
        var boulders = (await db.Boulders.AsNoTracking().Where(b => b.WallId == wallId).OrderBy(b => b.Id)
                .Select(b => new { b.Id, b.IsHistoric, b.IsArchived, b.NeedsReview, b.Generation, b.ParentBoulderId, b.LostHold }).ToListAsync(ct))
            .Select(b => new BoulderState(
                b.Id, b.IsHistoric, b.IsArchived, b.NeedsReview, b.Generation, marks[b.Id].OrderBy(m => m.Hold).ToList(), b.ParentBoulderId, b.LostHold))
            .ToList();
        var links = (await db.HoldLinks.AsNoTracking().Where(l => l.WallId == wallId).OrderBy(l => l.Id).ToListAsync(ct))
            .Select(l => new LinkState(l.HoldAId, l.HoldBId, l.Kind, l.CreatedAt))
            .ToList();
        var holds = await db.Holds.AsNoTracking()
            .Where(h => h.WallPanelId != null && panels.Contains(h.WallPanelId.Value)).OrderBy(h => h.Id).ToListAsync(ct);
        var finalized = await db.Walls.IgnoreQueryFilters().AsNoTracking().Where(w => w.Id == wallId)
            .Select(w => w.LinksFinalizedGeneration == w.CurrentGeneration).FirstAsync(ct);
        return new WallState(boulders, links, panels, holds.ToDictionary(h => h.Id, Print), finalized);
    }

    /// <summary>A short hash of a state, to see whether the wall changed since the preview.</summary>
    public static string Version(WallState state) => Hash(state.ToJson());

    /// <summary>
    /// Only what a person edits: 3D placement and measurements are rewritten by the app on its own. The pull direction and
    /// the squeeze axis are appended only when set, so the print of a hold without one is what it was before pull directions existed (stored
    /// states compare equal). The product is left out: an app admin's merge repoints holds on every wall, and that is not
    /// an edit of this wall that should keep an earlier wall update from being undone. The set member is left out for the
    /// same reason (a merge gives holds the other product's ids), so a set name changed by hand does not count either.
    /// </summary>
    public static string Print(Hold h) => Hash(JsonSerializer.Serialize(Printed(h)));

    private static object?[] Printed(Hold h)
    {
        object?[] edited =
        [
            h.X, h.Y, h.Radius, h.ShapePoints, h.ShapeHoles, h.Name, h.Color, h.Material, h.Category, h.HandType, h.IsOnKickboard, h.StackedOnHoldId,
        ];
        object?[] pulled = h.PullDx is null && h.PullDy is null ? edited : [.. edited, h.PullDx, h.PullDy];

        // Marked, so a hold with only a squeeze axis never prints like one with only a pull direction.
        object?[] squeezed = h.SqueezeDx is null && h.SqueezeDy is null ? pulled : [.. pulled, "squeeze", h.SqueezeDx, h.SqueezeDy];

        // Added only when set, so a hold recorded without them still prints as it did.
        object?[] mounted = h.Mount is null ? squeezed : [.. squeezed, "mount", h.Mount];
        object?[] turned = h.TurnDeg is null ? mounted : [.. mounted, "turn", h.TurnDeg, h.TurnFrameId];
        object?[] handed = h.ForHand == HoldForHand.NotSaid ? turned : [.. turned, "hand", h.ForHand];
        return h.UseWallArrow ? [.. handed, "wall-arrow"] : handed;
    }

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
}
