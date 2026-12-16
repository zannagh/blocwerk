// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Moderation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <inheritdoc />
public sealed class WallStyleService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    IKioskContext kioskContext,
    ILogger<WallStyleService> logger) : IWallStyleService
{
    private const string ChangedMeanwhileMessage = "Somebody else changed the styles at the same time. Try again.";

    public async Task<BoulderStyleCatalog> GetCatalogAsync(Guid wallId)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        return await WallStyleQueries.CatalogAsync(db, wallId);
    }

    public async Task<WallStyleDefinition> AddAsync(Guid wallId, string name)
    {
        try
        {
            return await TryAddAsync(wallId, name);
        }
        catch (DbUpdateException ex) when (DatabaseErrors.IsUniqueViolation(ex))
        {
            // Another admin took the bit or the name. Read again: a free bit is picked, a taken name is refused.
            return await SavedAsync(() => TryAddAsync(wallId, name));
        }
    }

    public Task RenameAsync(Guid wallId, BoulderStyle flag, string name) => SavedAsync(() => ChangeAsync(wallId, (_, own) =>
    {
        var style = Own(own, flag);
        style.Name = CheckedName(name, own, flag, style.Name);
        return true;
    }));

    public Task SetHiddenAsync(Guid wallId, BoulderStyle flag, bool hidden) => ChangeAsync(wallId, (_, own) =>
    {
        Own(own, flag).IsHidden = hidden;
        return true;
    });

    private static async Task<T> SavedAsync<T>(Func<Task<T>> change)
    {
        try
        {
            return await change();
        }
        catch (DbUpdateException ex) when (DatabaseErrors.IsUniqueViolation(ex))
        {
            throw new UserFacingException(ChangedMeanwhileMessage);
        }
    }

    private Task<WallStyleDefinition> TryAddAsync(Guid wallId, string name) => ChangeAsync(wallId, (db, own) =>
    {
        if (own.Count >= BoulderStyles.MaxCustom)
        {
            throw new UserFacingException($"A wall can have {BoulderStyles.MaxCustom} styles of its own. Rename or reuse a hidden one.");
        }

        var taken = own.Aggregate(BoulderStyle.None, (acc, s) => acc | s.Flag);
        var flag = Enumerable.Range(BoulderStyles.FirstCustomBit, BoulderStyles.MaxCustom)
            .Select(bit => (BoulderStyle)(1 << bit))
            .First(f => !taken.HasFlag(f));
        var style = new WallStyle { WallId = wallId, Flag = flag, Name = CheckedName(name, own, flag) };
        db.WallStyles.Add(style);
        return new WallStyleDefinition(flag, style.Name, false);
    });

    private static WallStyle Own(List<WallStyle> own, BoulderStyle flag) =>
        own.FirstOrDefault(s => s.Flag == flag) ?? throw new UserFacingException("This wall has no such style.");

    // Names are what the boulders document and the apps identify a style by, so they are unique per wall.
    private static string CheckedName(string? name, List<WallStyle> own, BoulderStyle self, string? stored = null)
    {
        ProhibitedWordList.EnsureAllowedChange(name, stored);
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > WallStyle.NameMaxLength || trimmed.Any(char.IsControl))
        {
            throw new UserFacingException($"A style name has 1 to {WallStyle.NameMaxLength} characters.");
        }

        var used = BoulderStyles.Definitions.Select(d => d.Label)
            .Concat(own.Where(s => s.Flag != self).Select(s => s.Name))
            .Append("All");
        return used.Contains(trimmed, StringComparer.OrdinalIgnoreCase)
            ? throw new UserFacingException($"There is already a style called {trimmed}.")
            : trimmed;
    }

    private async Task<T> ChangeAsync<T>(Guid wallId, Func<BlocwerkDbContext, List<WallStyle>, T> change)
    {
        KioskGuard.EnsureNotKiosk(kioskContext, "Changing a wall's styles");
        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);

        var own = await db.WallStyles.Where(s => s.WallId == wallId).ToListAsync();
        var result = change(db, own);
        await db.SaveChangesAsync();
        logger.LogInformation("Styles of wall {WallId} changed by {UserId}", wallId, user.Id);
        return result;
    }
}
