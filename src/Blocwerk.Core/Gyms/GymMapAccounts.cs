// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>What happens to a person's mark on gyms' maps when their account is erased or merged into another.</summary>
internal static class GymMapAccounts
{
    /// <summary>The maps and their versions stay, without the erased person.</summary>
    public static Task EraseAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct) => MoveAsync(db, userId, null, ct);

    /// <summary>The source's become the target's.</summary>
    public static Task MergeAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId) => MoveAsync(db, sourceUserId, targetUserId, default);

    private static async Task MoveAsync(BlocwerkDbContext db, Guid from, Guid? to, CancellationToken ct)
    {
        await db.GymPlans.Where(p => p.DraftById == from).ExecuteUpdateAsync(s => s.SetProperty(p => p.DraftById, to), ct);
        await db.GymPlanVersions.Where(v => v.PublishedById == from).ExecuteUpdateAsync(s => s.SetProperty(v => v.PublishedById, to), ct);
    }
}
