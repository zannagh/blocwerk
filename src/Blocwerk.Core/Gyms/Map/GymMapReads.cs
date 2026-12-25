// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Public;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms.Map;

/// <summary>What the service reads more than once.</summary>
internal static class GymMapReads
{
    public static async Task<GymPlan?> PlanAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct) =>
        await db.GymPlans.FirstOrDefaultAsync(p => p.GymId == gymId, ct);

    public static async Task<GymMapDocument?> VersionAsync(BlocwerkDbContext db, Guid gymId, int? number, CancellationToken ct)
    {
        if (number is null)
        {
            return null;
        }

        var content = await db.GymPlanVersions.Where(v => v.GymId == gymId && v.Number == number).Select(v => v.Content).FirstOrDefaultAsync(ct);
        return content is null ? null : GymMapJson.Read(content);
    }

    /// <summary>The names of those among <paramref name="ids"/> who still help run the gym, as the list of its people shows them; anybody else is not named.</summary>
    public static async Task<Dictionary<Guid, string?>> NamesAsync(BlocwerkDbContext db, Guid gymId, IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var wanted = ids.OfType<Guid>().Distinct().ToList();
        var rows = await db.GymMembers.IgnoreQueryFilters()
            .Where(m => m.GymId == gymId && wanted.Contains(m.UserId) && m.User.DeletedAt == null && m.User.SuspendedAt == null)
            .Select(m => new { m.UserId, m.User.DisplayName, m.User.CustomDisplayName })
            .ToListAsync(ct);
        return rows.ToDictionary(
            r => r.UserId,
            r => (string?)(db.IsListedAsHidden(r.UserId) ? PlaceholderIdentity.DisplayName : GuestPeopleQueries.Shown(r.DisplayName, r.CustomDisplayName)));
    }

    public static async Task<string?> NameAsync(BlocwerkDbContext db, Guid gymId, Guid? userId, CancellationToken ct) =>
        userId is { } id ? (await NamesAsync(db, gymId, [id], ct)).GetValueOrDefault(id) : null;
}
