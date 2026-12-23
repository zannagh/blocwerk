// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

public partial class WallService
{
    public async Task<byte[]?> GetPhotoAsync(Guid wallId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.GetPhoto", wallId);
        try
        {
            // The photo IS the wall page. Without the same anonymous-kiosk allowance the page below
            // renders and every <img> 500s, which on a tablet looks exactly like the wall being
            // broken. This is a separate HTTP request, so the kiosk context is primed by the kiosk
            // middleware from the device cookie, not from a circuit.
            var viewerId = await ResolveViewerIdAsync(wallId);
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = viewerId;

            var wall = await db.Walls
                .AsNoTracking()
                .Where(w => w.Id == wallId)
                .Select(w => new { w.Photo })
                .FirstOrDefaultAsync();

            return wall?.Photo;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<byte[]?> GetPhotoByShareTokenAsync(Guid wallId, string shareToken)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.GetPhotoByShareToken", wallId);
        try
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = Guid.Empty;

            var wall = await db.Walls
                .AsNoTracking()
                .SharedWith(wallId, shareToken)
                .Select(w => new { w.Photo })
                .FirstOrDefaultAsync();

            return wall?.Photo;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<WallPhotoTag?> GetPhotoTagAsync(Guid wallId, string? shareToken)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.GetPhotoTag", wallId);
        try
        {
            // Same two gates as GetPhotoAsync/GetPhotoByShareTokenAsync, in the same order: a share
            // token reads anonymously, otherwise the membership filter (with the anonymous-kiosk
            // allowance) decides. Only the projection differs — metadata instead of the bytes.
            var viewerId = string.IsNullOrEmpty(shareToken) ? await ResolveViewerIdAsync(wallId) : Guid.Empty;
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = viewerId;

            var wall = await AccessibleWall(db, wallId, shareToken)
                .AsNoTracking()
                .Where(w => w.Photo != null)
                .Select(w => new { Length = w.Photo!.Length, w.PhotoContentType, w.CurrentGeneration, w.PhotoSha256 })
                .FirstOrDefaultAsync();

            return wall is null
                ? null
                : new WallPhotoTag(
                    wall.Length, wall.PhotoContentType, wall.CurrentGeneration, IsArchived: false, ContentHash.ToHex(wall.PhotoSha256));
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<WallPhoto?> GetPhotoForGenerationAsync(Guid wallId, int generation)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.GetPhotoForGeneration", wallId);
        try
        {
            // As GetPhotoAsync: a historic boulder opened on the tablet renders against the photo of
            // the generation it was set on.
            var viewerId = await ResolveViewerIdAsync(wallId);
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = viewerId;

            return await ResolveGenerationPhotoAsync(db, db.Walls.Where(w => w.Id == wallId), wallId, generation);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<WallPhoto?> GetPhotoForGenerationByShareTokenAsync(Guid wallId, string shareToken, int generation)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.GetPhotoForGenerationByShareToken", wallId);
        try
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = Guid.Empty;

            return await ResolveGenerationPhotoAsync(
                db,
                db.Walls.SharedWith(wallId, shareToken),
                wallId,
                generation);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<WallPhotoTag?> GetPhotoTagForGenerationAsync(Guid wallId, string? shareToken, int generation)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.GetPhotoTagForGeneration", wallId);
        try
        {
            var viewerId = string.IsNullOrEmpty(shareToken) ? await ResolveViewerIdAsync(wallId) : Guid.Empty;
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = viewerId;

            // Mirrors ResolveGenerationPhotoAsync's fallback exactly (current-or-newer generation
            // resolves to the live photo, older to the archived reset row) so the tag always
            // describes the bytes the byte route would return.
            var wall = await AccessibleWall(db, wallId, shareToken)
                .AsNoTracking()
                .Select(w => new
                {
                    Length = w.Photo == null ? 0 : w.Photo.Length,
                    w.PhotoContentType,
                    w.CurrentGeneration,
                    w.PhotoSha256,
                })
                .FirstOrDefaultAsync();

            if (wall is null)
            {
                return null;
            }

            if (generation >= wall.CurrentGeneration)
            {
                if (await CurrentWallPhoto.TagAsync(db, wallId) is { } current)
                {
                    return current;
                }

                return wall.Length == 0
                    ? null
                    : new WallPhotoTag(
                        wall.Length, wall.PhotoContentType, wall.CurrentGeneration, IsArchived: false, ContentHash.ToHex(wall.PhotoSha256));
            }

            var reset = await db.WallResets
                .AsNoTracking()
                .Where(r => r.WallId == wallId && r.Generation == generation && r.PreviousPhoto != null)
                .Select(r => new { Length = r.PreviousPhoto!.Length, r.PreviousPhotoContentType, r.PreviousPhotoSha256 })
                .FirstOrDefaultAsync();

            // A retired generation is content-addressed by its number and is never rewritten, so the
            // browser may hold it without revalidating.
            return reset is null
                ? null
                : new WallPhotoTag(
                    reset.Length, reset.PreviousPhotoContentType, generation, IsArchived: true, ContentHash.ToHex(reset.PreviousPhotoSha256));
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// Resolves a generation to a photo: the live photo for the current generation and
    /// beyond, otherwise the archived photo of the reset that retired it.
    /// </summary>
    /// <summary>
    /// The wall as this caller may see it: filtered by the share token when one was supplied,
    /// otherwise left to the context's membership query filter.
    /// </summary>
    private static IQueryable<Wall> AccessibleWall(BlocwerkDbContext db, Guid wallId, string? shareToken) =>
        string.IsNullOrEmpty(shareToken)
            ? db.Walls.Where(w => w.Id == wallId)
            : db.Walls.SharedWith(wallId, shareToken);

    private static async Task<WallPhoto?> ResolveGenerationPhotoAsync(
        BlocwerkDbContext db,
        IQueryable<Wall> accessibleWall,
        Guid wallId,
        int generation)
    {
        var wall = await accessibleWall
            .AsNoTracking()
            .Select(w => new { w.Photo, w.PhotoContentType, w.CurrentGeneration })
            .FirstOrDefaultAsync();

        if (wall == null)
        {
            return null;
        }

        if (generation >= wall.CurrentGeneration)
        {
            if (await CurrentWallPhoto.ReadAsync(db, wallId) is { } current)
            {
                return current;
            }

            return wall.Photo == null ? null : new WallPhoto(wall.Photo, wall.PhotoContentType);
        }

        var reset = await db.WallResets
            .AsNoTracking()
            .Where(r => r.WallId == wallId && r.Generation == generation)
            .Select(r => new { r.PreviousPhoto, r.PreviousPhotoContentType })
            .FirstOrDefaultAsync();

        return reset?.PreviousPhoto == null
            ? null
            : new WallPhoto(reset.PreviousPhoto, reset.PreviousPhotoContentType);
    }
}
