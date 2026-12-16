// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Demo;

/// <inheritdoc />
internal sealed class DemoAdminService(RootDbContextFactory contexts, ICurrentUserService currentUser, DemoWallCopy copy)
    : IDemoAdminService
{
    /// <inheritdoc />
    public async Task<bool> IsAppAdminAsync(CancellationToken ct)
    {
        try
        {
            var user = await currentUser.GetCurrentUserAsync();
            await using var db = contexts.CreateDbContext();
            return await AppAdminGuard.IsAppAdminAsync(db, user.Id, ct);
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<DemoCard> CardAsync(Guid wallId, CancellationToken ct)
    {
        await EnsureAdminAsync(ct);
        await using var db = contexts.CreateDbContext();
        var wall = await Walls(db).Where(w => w.Id == wallId)
                       .Select(w => new { w.IsDemo, w.ShareToken, w.DemoSourceWallId }).FirstOrDefaultAsync(ct)
                   ?? throw new InvalidOperationException("The wall does not exist.");
        if (wall.IsDemo)
        {
            var source = await Walls(db).Where(w => w.Id == wall.DemoSourceWallId).Select(w => w.Name).FirstOrDefaultAsync(ct);
            return new DemoCard(true, wallId, wall.ShareToken, source is null ? null : wall.DemoSourceWallId, source);
        }

        var demo = await Walls(db).Where(w => w.IsDemo && w.DemoSourceWallId == wallId)
            .Select(w => new { w.Id, w.ShareToken }).FirstOrDefaultAsync(ct);
        return new DemoCard(false, demo?.Id, demo?.ShareToken, wallId, null);
    }

    /// <inheritdoc />
    public async Task<DemoCopyResult> CreateAsync(Guid sourceWallId, CancellationToken ct)
    {
        await EnsureAdminAsync(ct);
        await using (var db = contexts.CreateDbContext())
        {
            if (await Walls(db).AnyAsync(w => w.IsDemo && w.DemoSourceWallId == sourceWallId, ct))
            {
                throw new InvalidOperationException("This wall has a demo already: refresh it instead.");
            }
        }

        return await copy.CreateAsync(sourceWallId, ct);
    }

    /// <inheritdoc />
    public async Task<DemoCopyResult> RefreshAsync(Guid demoWallId, CancellationToken ct)
    {
        await EnsureAdminAsync(ct);
        return await copy.RefreshAsync(demoWallId, ct);
    }

    /// <inheritdoc />
    public async Task<DemoLookOverSheet> LookOverAsync(Guid demoWallId, CancellationToken ct)
    {
        await EnsureAdminAsync(ct);
        await using var db = contexts.CreateDbContext();
        var (demo, source) = await DemoAndSourceAsync(db, demoWallId, ct);
        var items = await DemoLookOverList.BuildAsync(db, source, demo.Id, ct);
        return new DemoLookOverSheet(demo.Id, demo.ShareToken!, source.Id, source.Name, items);
    }

    /// <inheritdoc />
    public async Task<DemoCopyResult> SaveLookOverAsync(Guid demoWallId, IReadOnlyList<DemoLookOverEdit> edits, CancellationToken ct)
    {
        await EnsureAdminAsync(ct);
        await using (var db = contexts.CreateDbContext())
        {
            var (demo, source) = await DemoAndSourceAsync(db, demoWallId, ct);
            DemoLookOverRules.Check(await DemoLookOverList.BuildAsync(db, source, demo.Id, ct), edits);
            await StoreAsync(db, demo.Id, edits, ct);
        }

        return await copy.RefreshAsync(demoWallId, ct);
    }

    private static IQueryable<Wall> Walls(BlocwerkDbContext db) => db.Walls.IgnoreQueryFilters().AsNoTracking();

    private static async Task<(Wall Demo, Wall Source)> DemoAndSourceAsync(BlocwerkDbContext db, Guid demoWallId, CancellationToken ct)
    {
        var demo = await Walls(db).FirstOrDefaultAsync(w => w.Id == demoWallId && w.IsDemo, ct)
                   ?? throw new InvalidOperationException("The demo wall does not exist.");
        var source = await Walls(db).FirstOrDefaultAsync(w => w.Id == demo.DemoSourceWallId, ct)
                     ?? throw new InvalidOperationException("The demo's source wall is gone.");
        return (demo, source);
    }

    private static async Task StoreAsync(BlocwerkDbContext db, Guid demoId, IReadOnlyList<DemoLookOverEdit> edits, CancellationToken ct)
    {
        var stored = await db.DemoLookOverChoices.Where(c => c.DemoWallId == demoId).ToListAsync(ct);
        foreach (var edit in edits)
        {
            var row = stored.FirstOrDefault(c => c.Kind == edit.Kind && c.Original == edit.Original);
            var name = DemoLookOverRules.Clean(edit.Replacement);
            if (name is null && edit.Photo == DemoPhotoChoice.Keep)
            {
                if (row is not null)
                {
                    db.DemoLookOverChoices.Remove(row);
                    stored.Remove(row);
                }

                continue;
            }

            if (row is null)
            {
                row = new DemoLookOverChoice { DemoWallId = demoId, Kind = edit.Kind, Original = edit.Original };
                db.DemoLookOverChoices.Add(row);
                stored.Add(row);
            }

            (row.Replacement, row.Photo, row.UpdatedAt) = (name, edit.Photo, DateTimeOffset.UtcNow);
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureAdminAsync(CancellationToken ct)
    {
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = contexts.CreateDbContext();
        await AppAdminGuard.EnsureAppAdminAsync(db, user.Id, ct);
    }
}
