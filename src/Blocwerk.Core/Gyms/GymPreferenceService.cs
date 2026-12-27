// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <inheritdoc cref="IGymPreferenceService"/>
/// <param name="contexts">The database.</param>
/// <param name="currentUser">Who asks.</param>
/// <param name="kiosk">Refuses a tablet.</param>
public sealed class GymPreferenceService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    IKioskContext? kiosk = null) : IGymPreferenceService
{
    /// <summary>The refusal of a grade or style that is too long to be one.</summary>
    public const string TooLongMessage = "That filter is too long.";

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Guid>> FavouriteIdsAsync(CancellationToken ct = default)
    {
        var (db, userId) = await OpenAsync(ct);
        await using var held = db;
        return await db.GymFavourites.Where(f => f.UserId == userId).OrderBy(f => f.CreatedAt).ThenBy(f => f.GymId).Select(f => f.GymId).ToListAsync(ct);
    }

    /// <inheritdoc/>
    public async Task SetFavouriteAsync(Guid gymId, bool on, CancellationToken ct = default)
    {
        var (db, userId) = await OpenAsync(ct);
        await using var held = db;
        var own = await db.GymFavourites.FirstOrDefaultAsync(f => f.UserId == userId && f.GymId == gymId, ct);
        if (!on)
        {
            if (own is not null)
            {
                db.GymFavourites.Remove(own);
                await db.SaveChangesAsync(ct);
            }

            return;
        }

        await EnsureReadableAsync(db, gymId, userId, ct);
        if (own is null)
        {
            db.GymFavourites.Add(new GymFavourite { UserId = userId, GymId = gymId });
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // A second request starred it first: the unique index kept that row, which is the answer asked for.
            }
        }
    }

    /// <inheritdoc/>
    public async Task<GymFilterMemory?> FilterAsync(Guid gymId, CancellationToken ct = default)
    {
        var (db, userId) = await OpenAsync(ct);
        await using var held = db;
        var row = await db.GymMapFilterMemories.AsNoTracking().FirstOrDefaultAsync(m => m.UserId == userId && m.GymId == gymId, ct);
        return row is null
            ? null
            : new GymFilterMemory(row.Colors.Split(',', StringSplitOptions.RemoveEmptyEntries), row.From, row.To, row.Like);
    }

    /// <inheritdoc/>
    public async Task SaveFilterAsync(Guid gymId, GymFilterMemory? filter, CancellationToken ct = default)
    {
        var kept = Clean(filter);
        var (db, userId) = await OpenAsync(ct);
        await using var held = db;
        var row = await db.GymMapFilterMemories.FirstOrDefaultAsync(m => m.UserId == userId && m.GymId == gymId, ct);
        if (kept is null)
        {
            if (row is not null)
            {
                db.GymMapFilterMemories.Remove(row);
                await db.SaveChangesAsync(ct);
            }

            return;
        }

        await EnsureReadableAsync(db, gymId, userId, ct);
        if (row is null)
        {
            row = new GymMapFilterMemory { UserId = userId, GymId = gymId };
            db.GymMapFilterMemories.Add(row);
        }

        Fill(row, kept);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (db.Entry(row).State == EntityState.Added)
        {
            // A second save of the same person's filter inserted the row first: this one then replaces what it wrote.
            db.Entry(row).State = EntityState.Detached;
            var first = await db.GymMapFilterMemories.FirstAsync(m => m.UserId == userId && m.GymId == gymId, ct);
            Fill(first, kept);
            await db.SaveChangesAsync(ct);
        }
    }

    private static void Fill(GymMapFilterMemory row, GymFilterMemory kept) =>
        (row.Colors, row.From, row.To, row.Like, row.UpdatedAt) = (string.Join(',', kept.Colors), kept.From, kept.To, kept.Like, DateTimeOffset.UtcNow);

    // Only the known colours, each once, in the order given; the rest trimmed, empty ones none. Null when nothing is left.
    private static GymFilterMemory? Clean(GymFilterMemory? filter)
    {
        if (filter is null)
        {
            return null;
        }

        var colors = filter.Colors.Select(c => c.Trim().ToLowerInvariant()).Where(SectionColors.Keys.Contains).Distinct().ToList();
        var cleaned = new GymFilterMemory(
            colors,
            Trim(filter.From, GymMapFilterMemory.GradeMaxLength),
            Trim(filter.To, GymMapFilterMemory.GradeMaxLength),
            Trim(filter.Like, GymMapFilterMemory.LikeMaxLength));
        return cleaned.IsEmpty ? null : cleaned;
    }

    private static string? Trim(string? value, int most)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        return text.Length <= most ? text : throw new UserFacingException(TooLongMessage);
    }

    // A gym is read by anybody while it is not hidden, and while hidden by its members and app admins only.
    private static async Task EnsureReadableAsync(BlocwerkDbContext db, Guid gymId, Guid userId, CancellationToken ct)
    {
        var appAdmin = await AppAdminGuard.IsAppAdminAsync(db, userId, ct);
        if (!await db.Gyms.AnyAsync(g => g.Id == gymId && (!g.IsHidden || appAdmin || g.Members.Any(m => m.UserId == userId)), ct))
        {
            throw new InvalidOperationException(GymService.NotFoundMessage);
        }
    }

    private async Task<(BlocwerkDbContext Db, Guid UserId)> OpenAsync(CancellationToken ct)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "A gym's preferences");
        var user = await currentUser.GetCurrentUserAsync();
        var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        return (db, user.Id);
    }
}
