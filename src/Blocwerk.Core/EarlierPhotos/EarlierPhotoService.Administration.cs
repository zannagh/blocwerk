// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.EarlierPhotos;

/// <content><see cref="IEarlierPhotoAdministration"/>: the same list and removal for an administrator of the installation.</content>
public sealed partial class EarlierPhotoService
{
    /// <summary>The most walls one search returns.</summary>
    public const int WallLimit = 20;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<EarlierPhotoWall>> FindWallsAsync(string? nameOrAddress, CancellationToken ct = default)
    {
        await using var db = await OpenAsAdministratorAsync(ct);
        var term = nameOrAddress?.Trim().ToLowerInvariant() ?? string.Empty;
        var walls = Walls(db);
        if (WallIdInAddress().Match(term) is { Success: true } address)
        {
            var id = Guid.Parse(address.Value);
            walls = walls.Where(w => w.Id == id);
        }
        else if (term.Length < 2)
        {
            return [];
        }
        else
        {
            walls = walls.Where(w => w.Name.ToLower().Contains(term));
        }

        return await walls.OrderBy(w => w.Name).ThenBy(w => w.Id).Take(WallLimit).Select(w => new EarlierPhotoWall(w.Id, w.Name)).ToListAsync(ct);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<EarlierPhoto>> LookAsync(Guid wallId, CancellationToken ct = default)
    {
        await using var db = await OpenAsAdministratorAsync(wallId, ct);
        logger.LogInformation("Administrator {UserId} looks at the earlier photos of wall {WallId}", db.CurrentUserId, wallId);

        // Who of the wall removed one before is not theirs to see.
        return (await ListAsync(db, wallId, ct)).Where(p => !p.IsTodays).Select(p => p with { RemovedBy = null }).ToList();
    }

    /// <inheritdoc/>
    public async Task<EarlierPhotoFile?> PhotoAsync(Guid wallId, EarlierPhotoKind kind, Guid id, CancellationToken ct = default)
    {
        await using var db = await OpenAsAdministratorAsync(wallId, ct);
        if ((await ListAsync(db, wallId, ct)).FirstOrDefault(p => p.Kind == kind && p.Id == id) is not { RemovedAt: null, IsTodays: false, Sha: { } sha })
        {
            return null;
        }

        var photo = kind == EarlierPhotoKind.Panel
            ? await db.WallPanels.IgnoreQueryFilters().AsNoTracking().Where(p => p.Id == id && p.WallId == wallId && p.PhotoRemovedAt == null)
                .Select(p => new { Bytes = p.Photo, Type = p.PhotoContentType }).FirstOrDefaultAsync(ct)
            : await db.WallResets.IgnoreQueryFilters().AsNoTracking().Where(r => r.Id == id && r.WallId == wallId && r.PhotoRemovedAt == null)
                .Select(r => new { Bytes = r.PreviousPhoto, Type = r.PreviousPhotoContentType }).FirstOrDefaultAsync(ct);
        if (photo?.Bytes is not { } bytes)
        {
            return null;
        }

        logger.LogInformation("Administrator {UserId} looks at earlier photo {Kind} {Id} of wall {WallId}", db.CurrentUserId, kind, id, wallId);
        return new EarlierPhotoFile(sha, bytes, photo.Type ?? "image/jpeg");
    }

    /// <inheritdoc/>
    public async Task<EarlierPhotoRemoval> RemoveAsAdministratorAsync(Guid wallId, EarlierPhotoKind kind, Guid id, CancellationToken ct = default)
    {
        await using var db = await OpenAsAdministratorAsync(wallId, ct);
        logger.LogInformation("Administrator {UserId} removes earlier photo {Kind} {Id} of wall {WallId}", db.CurrentUserId, kind, id, wallId);
        return await RemoveAsync(db, wallId, kind, id, ct);
    }

    // A demo's photos are its wall's: removing one there removes it here too. A gym's section has none.
    private static IQueryable<Entities.Wall> Walls(BlocwerkDbContext db) =>
        db.Walls.IgnoreQueryFilters().AsNoTracking().OnlyBoards().Where(w => !w.IsDemo);

    [GeneratedRegex("[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}", RegexOptions.CultureInvariant)]
    private static partial Regex WallIdInAddress();

    private async Task<BlocwerkDbContext> OpenAsAdministratorAsync(Guid wallId, CancellationToken ct)
    {
        var db = await OpenAsAdministratorAsync(ct);
        if (await Walls(db).AnyAsync(w => w.Id == wallId, ct))
        {
            return db;
        }

        await db.DisposeAsync();
        throw new UserFacingException("This wall is not there any more.");
    }

    private Task<BlocwerkDbContext> OpenAsAdministratorAsync(CancellationToken ct) =>
        OpenAsync((db, userId) => AppAdminGuard.EnsureAppAdminAsync(db, userId, ct), ct);
}
