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
public sealed class WallHoldTypeService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    IKioskContext kioskContext,
    ILogger<WallHoldTypeService> logger) : IWallHoldTypeService
{
    private const string ChangedMeanwhileMessage = "Somebody else changed the hold types at the same time. Try again.";

    public async Task<BoulderHoldTypeCatalog> GetCatalogAsync(Guid wallId)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        return await WallHoldTypeQueries.CatalogAsync(db, wallId);
    }

    public async Task<WallHoldTypeDefinition> AddAsync(Guid wallId, string name)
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

    public Task RenameAsync(Guid wallId, BoulderHoldType flag, string name) => SavedAsync(() => ChangeAsync(wallId, (_, own) =>
    {
        var type = Own(own, flag);
        type.Name = CheckedName(name, own, flag, type.Name);
        return true;
    }));

    public Task SetHiddenAsync(Guid wallId, BoulderHoldType flag, bool hidden) => ChangeAsync(wallId, (_, own) =>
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

    private Task<WallHoldTypeDefinition> TryAddAsync(Guid wallId, string name) => ChangeAsync(wallId, (db, own) =>
    {
        if (own.Count >= BoulderHoldTypes.MaxCustom)
        {
            throw new UserFacingException(
                $"A wall can have {BoulderHoldTypes.MaxCustom} hold types of its own. Rename or reuse a hidden one.");
        }

        var taken = own.Aggregate(BoulderHoldType.None, (acc, t) => acc | t.Flag);
        var flag = Enumerable.Range(BoulderHoldTypes.FirstCustomBit, BoulderHoldTypes.MaxCustom)
            .Select(bit => (BoulderHoldType)(1 << bit))
            .First(f => !taken.HasFlag(f));
        var type = new WallHoldType { WallId = wallId, Flag = flag, Name = CheckedName(name, own, flag) };
        db.WallHoldTypes.Add(type);
        return new WallHoldTypeDefinition(flag, type.Name, false);
    });

    private static WallHoldType Own(List<WallHoldType> own, BoulderHoldType flag) =>
        own.FirstOrDefault(t => t.Flag == flag) ?? throw new UserFacingException("This wall has no such hold type.");

    // Names are what the boulders document, the requests and the apps identify a type by, so they are unique per wall and
    // never read as a built-in type (Heel hook, HeelHook, heel-hook) or a link value (custom-16).
    private static string CheckedName(string? name, List<WallHoldType> own, BoulderHoldType self, string? stored = null)
    {
        ProhibitedWordList.EnsureAllowedChange(name, stored);
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > WallHoldType.NameMaxLength || trimmed.Any(char.IsControl))
        {
            throw new UserFacingException($"A hold type name has 1 to {WallHoldType.NameMaxLength} characters.");
        }

        var taken = BoulderHoldTypes.FromSlug(trimmed) is not null
            || string.Equals(trimmed, "All", StringComparison.OrdinalIgnoreCase)
            || own.Any(t => t.Flag != self && string.Equals(t.Name, trimmed, StringComparison.OrdinalIgnoreCase));
        return taken ? throw new UserFacingException($"There is already a hold type called {trimmed}.") : trimmed;
    }

    private async Task<T> ChangeAsync<T>(Guid wallId, Func<BlocwerkDbContext, List<WallHoldType>, T> change)
    {
        KioskGuard.EnsureNotKiosk(kioskContext, "Changing a wall's hold types");
        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);

        var own = await db.WallHoldTypes.Where(t => t.WallId == wallId).ToListAsync();
        var result = change(db, own);
        await db.SaveChangesAsync();
        logger.LogInformation("Hold types of wall {WallId} changed by {UserId}", wallId, user.Id);
        return result;
    }
}
