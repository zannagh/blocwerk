// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>Reads of the shared manufacturers, and the look-alike test for the admins' duplicate list.</summary>
internal static class HoldManufacturerQueries
{
    /// <summary>
    /// The current manufacturers with their current product counts, by name. With <paramref name="offeredTo"/>, only those
    /// offered to that reader: approved ones, their own waiting ones and those they have a product of (see
    /// <see cref="HoldProductViewer"/>); without, all of them (the app admins' page).
    /// </summary>
    public static async Task<List<HoldManufacturerView>> ViewsAsync(
        BlocwerkDbContext db, HoldProductViewer? offeredTo = null, CancellationToken ct = default)
    {
        var query = db.HoldManufacturers.AsNoTracking().Where(m => m.MergedIntoId == null);

        // Counted like the lists: only the products this reader is offered.
        var all = offeredTo is null or { IsAppAdmin: true };
        var me = offeredTo is { UserId: var id } && id != Guid.Empty ? (Guid?)id : null;
        if (!all)
        {
            query = query.Where(m => m.Approval == HoldApproval.Approved || m.CreatedByUserId == me
                || db.HoldProducts.Any(p => p.ManufacturerId == m.Id && p.MergedIntoId == null && p.CreatedByUserId == me));
        }

        var rows = await query
            .Select(m => new
            {
                m.Id, m.Name, m.MatchKey,
                Count = db.HoldProducts.Count(p => p.ManufacturerId == m.Id && p.MergedIntoId == null
                    && (all || p.Approval == HoldApproval.Approved || p.CreatedByUserId == me)),
            })
            .ToListAsync(ct);
        return [.. rows.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).Select(r => new HoldManufacturerView(r.Id, r.Name, r.Count))];
    }

    /// <summary>
    /// Whether two match keys likely name one maker: one contains the other ("EUROHOLDS" in "EUROHOLDSLTD"), or they are
    /// a small edit apart (a typo).
    /// </summary>
    public static bool LookAlike(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0)
        {
            return false;
        }

        if ((a.Length >= 4 && b.Contains(a, StringComparison.Ordinal)) || (b.Length >= 4 && a.Contains(b, StringComparison.Ordinal)))
        {
            return true;
        }

        return Math.Min(a.Length, b.Length) >= 5 && Distance(a, b) <= 2;
    }

    private static int Distance(string a, string b)
    {
        var previous = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var current = new int[b.Length + 1];
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }

            previous = current;
        }

        return previous[b.Length];
    }
}
