// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets;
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
        try
        {
            // Not live: nobody reads it before the admin's first look-over is saved.
            return await copy.CreateAsync(sourceWallId, live: false, ct);
        }
        catch (DbUpdateException ex) when (DatabaseErrors.IsUniqueViolation(ex) && IsSecondDemo(ex))
        {
            throw new InvalidOperationException("This wall has a demo already: refresh it instead.", ex);
        }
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
        return new DemoLookOverSheet(demo.Id, demo.ShareToken, source.Id, source.Name, items);
    }

    /// <inheritdoc />
    public async Task<DemoCopyResult> SaveLookOverAsync(Guid demoWallId, IReadOnlyList<DemoLookOverEdit> edits, CancellationToken ct)
    {
        await EnsureAdminAsync(ct);
        try
        {
            return await SaveOnceAsync(demoWallId, edits, ct);
        }
        catch (DbUpdateException ex) when (DatabaseErrors.IsUniqueViolation(ex))
        {
            // Another save stored a choice for the same name or photo meanwhile: merge over it.
            return await SaveOnceAsync(demoWallId, edits, ct);
        }
    }

    /// <inheritdoc />
    public async Task<(byte[] Bytes, string ContentType)?> PhotoAsync(Guid demoWallId, string sha, CancellationToken ct)
    {
        await EnsureAdminAsync(ct);
        await using var db = contexts.CreateDbContext();
        var (_, source) = await DemoAndSourceAsync(db, demoWallId, ct);
        if (ContentHash.FromHex(sha) is not { } hash)
        {
            return null;
        }

        if (ContentHash.Same(source.PhotoSha256, hash))
        {
            return Cleaned(source.Photo, source.PhotoContentType);
        }

        var panel = await db.WallPanels.AsNoTracking().Where(p => p.WallId == source.Id && p.PhotoSha256 == hash)
            .Select(p => new { p.Photo, p.PhotoContentType }).FirstOrDefaultAsync(ct);
        return Cleaned(panel?.Photo, panel?.PhotoContentType);
    }

    /// <summary>
    /// One transaction: the choices are checked against the list and stored, the demo goes live on its first look-over,
    /// and the refresh copies with them, all under the refresh's locks; a failure keeps none of it.
    /// </summary>
    private Task<DemoCopyResult> SaveOnceAsync(Guid demoWallId, IReadOnlyList<DemoLookOverEdit> edits, CancellationToken ct) =>
        copy.RefreshAsync(
            demoWallId,
            async (db, demo, source, token) =>
            {
                var items = await DemoLookOverList.BuildAsync(db, source, demo.Id, token);
                DemoLookOverRules.Check(items, edits);
                await StoreAsync(db, demo.Id, items, edits, token);
                demo.ShareToken ??= WallTokens.Create();
            },
            ct);

    /// <summary>
    /// Whether the unique violation is on <c>IX_Walls_DemoSourceWallId</c>: PostgreSQL names the index, SQLite the column
    /// ("Walls.DemoSourceWallId"); both messages carry the column's name, and no other unique index does.
    /// </summary>
    /// <param name="ex">A unique violation.</param>
    /// <returns>True when it means a second demo of the wall.</returns>
    internal static bool IsSecondDemo(DbUpdateException ex) =>
        ex.InnerException?.Message.Contains(nameof(Wall.DemoSourceWallId), StringComparison.Ordinal) == true;

    private static (byte[] Bytes, string ContentType)? Cleaned(byte[]? photo, string? contentType) =>
        DemoPhotos.Clean(photo) is { } clean ? (clean, contentType ?? "image/jpeg") : null;

    private static IQueryable<Wall> Walls(BlocwerkDbContext db) => db.Walls.IgnoreQueryFilters().AsNoTracking().OnlyBoards();

    private static async Task<(Wall Demo, Wall Source)> DemoAndSourceAsync(BlocwerkDbContext db, Guid demoWallId, CancellationToken ct)
    {
        var demo = await Walls(db).FirstOrDefaultAsync(w => w.Id == demoWallId && w.IsDemo, ct)
                   ?? throw new InvalidOperationException("The demo wall does not exist.");
        var source = await Walls(db).FirstOrDefaultAsync(w => w.Id == demo.DemoSourceWallId, ct)
                     ?? throw new InvalidOperationException("The demo's source wall is gone.");
        return (demo, source);
    }

    private static async Task StoreAsync(
        BlocwerkDbContext db, Guid demoId, List<DemoLookOverItem> items, IReadOnlyList<DemoLookOverEdit> edits, CancellationToken ct)
    {
        var stored = await db.DemoLookOverChoices.Where(c => c.DemoWallId == demoId).ToListAsync(ct);
        foreach (var edit in edits)
        {
            var row = stored.FirstOrDefault(c => c.Kind == edit.Kind && c.Original == edit.Original);

            // The earlier photo is stored by its hash: a refresh shows exactly the one the list showed, or none.
            var name = edit.Photo == DemoPhotoChoice.EarlierPhoto
                ? items.First(i => i.Kind == edit.Kind && i.Original == edit.Original).EarlierSha
                : DemoLookOverRules.Clean(edit.Replacement);
            if (name is null && edit.Photo == DemoPhotoChoice.Keep && !DemoLookOverRules.IsPhoto(edit.Kind))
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
    }

    private async Task EnsureAdminAsync(CancellationToken ct)
    {
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = contexts.CreateDbContext();
        await AppAdminGuard.EnsureAppAdminAsync(db, user.Id, ct);
    }
}
