// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Public;

/// <summary>What the tests of the per-wall public flag share: the service, the grant, the stored flag and the audit entries.</summary>
internal static class PublicWallKit
{
    /// <summary>A checklist with every point confirmed.</summary>
    public static readonly PublicWallChecklist Confirmed = new(true, true, true);

    public static PublicWallService Service(
        WallTestHarness h, PublicWallsSwitch? publicWalls = null, DataDocumentStore? store = null, IKioskContext? kiosk = null) =>
        new(h.DbContextFactory, h.CurrentUser, publicWalls ?? PublicWallsSwitch.On, store ?? new DataDocumentStore(),
            NullLogger<PublicWallService>.Instance, kiosk);

    public static async Task<WallReadGrantKind> GrantAsync(WallTestHarness h, PublicWallsSwitch publicWalls)
    {
        await using var db = new PublicOnlyDbContextFactory(h.RootContextFactory, publicWalls).CreateDbContext();
        return (await PublicWalls.GrantAsync(db, h.WallId)).Kind;
    }

    public static async Task<bool> FlagAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return PublicWalls.IsFlagged(await db.Walls.IgnoreQueryFilters().AsNoTracking().SingleAsync(w => w.Id == h.WallId));
    }

    public static async Task<List<(ActivityType Type, Guid UserId)>> AuditAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var entries = await db.ActivityLog.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.WallId == h.WallId && (a.Type == ActivityType.WallMadePublic || a.Type == ActivityType.WallMadePrivate))
            .ToListAsync();
        return entries.OrderBy(a => a.Timestamp).Select(a => (a.Type, a.UserId)).ToList();
    }
}
