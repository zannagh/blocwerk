// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts.Grips;

/// <summary>Which frame and grips a wall's newly linked shape starts with.</summary>
internal static class ShapeInheritance
{
    /// <param name="db">The database.</param>
    /// <param name="model">The new shape, not yet saved; its frame and grips are set here.</param>
    /// <param name="own">The wall's shape it replaces, or null.</param>
    /// <param name="shared">Everybody's shape, if the wall may show it.</param>
    /// <param name="compared">What the comparison before the lock found, or null.</param>
    /// <param name="ct">Stops the work.</param>
    /// <exception cref="WallProductChangedException">The painted shape it replaces is not the one compared with.</exception>
    public static async Task ApplyAsync(
        BlocwerkDbContext db, HoldProductModel model, HoldProductModel? own, HoldProductModel? shared,
        ShapeComparison? compared, CancellationToken ct)
    {
        var replaced = own ?? shared;
        var from = Same(replaced, model) ? replaced : Same(shared, model) ? shared : null;
        if (from is null && replaced?.Grips is not null)
        {
            if (compared is null || compared.RowId != replaced.Id || compared.Version != replaced.Version)
            {
                throw new WallProductChangedException();
            }

            from = compared.Same ? replaced : null;
        }

        if (from is not null)
        {
            (model.FrameId, model.Grips) = (ShapeFrame.Effective(from.FrameId, from.Sha256), from.Grips);
            return;
        }

        // The same file is the same frame, also where one of them took over another's; the grips are that wall's.
        var twin = await db.HoldProductModels.AsNoTracking()
            .Where(m => m.ProductId == model.ProductId && m.Sha256 == model.Sha256 && m.FrameId != Guid.Empty)
            .Select(m => (Guid?)m.FrameId).FirstOrDefaultAsync(ct);
        (model.FrameId, model.Grips) = (twin ?? ShapeFrame.Of(model.Sha256), null);
    }

    private static bool Same(HoldProductModel? a, HoldProductModel b) => a is not null && a.Sha256.AsSpan().SequenceEqual(b.Sha256);
}
