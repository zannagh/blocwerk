// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <inheritdoc />
public sealed class GymSectionService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ILogger<GymSectionService> logger,
    IKioskContext? kiosk = null) : IGymSectionService
{
    /// <summary>The longest name.</summary>
    public const int NameMaxLength = 64;

    /// <summary>The most sections one gym can have, archived ones included.</summary>
    public const int MaxPerGym = 200;

    /// <summary>The refusal for anybody who does not help run the gym, and for a section or gym that is not there.</summary>
    public const string NotAllowed = "Only the gym's admins and moderators can see and change its sections.";

    /// <summary>The refusal of a missing or too long name.</summary>
    public const string NameMessage = "A section needs a name of at most 64 characters.";

    /// <summary>The refusal of a name another open section of the gym has.</summary>
    public const string SameNameMessage = "This gym already has a section with this name.";

    /// <summary>The refusal over <see cref="MaxPerGym"/>.</summary>
    public const string LimitMessage = "This gym has as many sections as it can have.";

    /// <inheritdoc />
    public async Task<IReadOnlyList<GymSectionView>> ListAsync(Guid gymId, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync(ct);
        await using var held = db;
        if (!await GymClimberAccess.RunsGymAsync(db, gymId, user.Id, ct))
        {
            throw new UnauthorizedAccessException(NotAllowed);
        }

        return await Sections(db, gymId).AsNoTracking()
            .OrderBy(w => !w.IsActive).ThenBy(w => w.Name).ThenBy(w => w.Id)
            .Select(w => new GymSectionView(w.Id, w.Name, !w.IsActive, db.Boulders.Count(b => b.WallId == w.Id && !b.IsArchived && !b.IsDraft)))
            .ToListAsync(ct);
    }

    /// <inheritdoc />
    public async Task<GymSectionView> AddAsync(Guid gymId, string name, CancellationToken ct = default)
    {
        var clean = Validate(name);
        var (db, user) = await OpenAsync(ct);
        await using var held = db;
        TermsGuard.EnsureAccepted(user, kiosk);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // One after the other with a hand-over, so the owner read here is still the gym's owner when this is saved.
        await GymRoleLock.TakeAsync(db, [gymId], ct);
        var owner = await db.Gyms.IgnoreQueryFilters().Where(g => g.Id == gymId).Select(g => (Guid?)g.OwnerId).FirstOrDefaultAsync(ct);

        // In update mode for good, for a version from before sections (BlocwerkDbContext.SectionInUpdateModeConstraint).
        var section = new Wall { Name = clean, Kind = WallKind.Section, GymId = gymId, OwnerId = owner ?? Guid.Empty, UnderMaintenance = true };
        if (owner is null || !await GymClimberAccess.OpenNewAsync(db, section, user.Id, ct))
        {
            throw new UnauthorizedAccessException(NotAllowed);
        }

        if (await Sections(db, gymId).CountAsync(ct) >= MaxPerGym)
        {
            throw new UserFacingException(LimitMessage);
        }

        await EnsureNameFreeAsync(db, section, clean, ct);
        db.Walls.Add(section);
        Log(db, section, user, GymLogType.SectionAdded);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("Section {SectionId} added to gym {GymId} by {UserId}", section.Id, gymId, user.Id);
        return new GymSectionView(section.Id, clean, false, 0);
    }

    /// <inheritdoc />
    public async Task RenameAsync(Guid sectionId, string name, CancellationToken ct = default)
    {
        var clean = Validate(name);
        var (db, section, user) = await ManageAsync(sectionId, ct);
        await using var held = db;
        await using var transaction = await LockAsync(db, section, ct);
        if (section.IsActive)
        {
            await EnsureNameFreeAsync(db, section, clean, ct);
        }

        section.Name = clean;
        Log(db, section, user, GymLogType.SectionRenamed);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    /// <inheritdoc />
    public async Task SetArchivedAsync(Guid sectionId, bool archived, CancellationToken ct = default)
    {
        var (db, section, user) = await ManageAsync(sectionId, ct);
        await using var held = db;
        await using var transaction = await LockAsync(db, section, ct);
        if (section.IsActive != archived)
        {
            return;
        }

        if (!archived)
        {
            await EnsureNameFreeAsync(db, section, section.Name, ct);
        }

        section.IsActive = !archived;
        Log(db, section, user, archived ? GymLogType.SectionArchived : GymLogType.SectionReopened);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("Section {SectionId} {Change} by {UserId}", sectionId, archived ? "archived" : "opened again", user.Id);
    }

    private static IQueryable<Wall> Sections(BlocwerkDbContext db, Guid gymId) =>
        db.Walls.IgnoreQueryFilters().Where(w => w.GymId == gymId && w.Kind == WallKind.Section);

    private static void Log(BlocwerkDbContext db, Wall section, User actor, GymLogType type) =>
        db.GymLog.Add(new GymLogEntry { GymId = section.GymId!.Value, ActorId = actor.Id, Type = type, Details = section.Name });

    // Names are compared one change after the other, so two sections never take the same one at once.
    private static async Task<IDbContextTransaction> LockAsync(BlocwerkDbContext db, Wall section, CancellationToken ct)
    {
        var transaction = await db.Database.BeginTransactionAsync(ct);
        await GymRoleLock.TakeAsync(db, [section.GymId!.Value], ct);
        await db.Entry(section).ReloadAsync(ct);
        return transaction;
    }

    internal static string Validate(string name)
    {
        var clean = name?.Trim();
        if (string.IsNullOrEmpty(clean) || clean.Length > NameMaxLength)
        {
            throw new UserFacingException(NameMessage);
        }

        ProhibitedWordList.EnsureAllowed(clean);
        return clean;
    }

    private static async Task EnsureNameFreeAsync(BlocwerkDbContext db, Wall section, string name, CancellationToken ct)
    {
        var lower = name.ToLowerInvariant();
        if (section.GymId is { } gymId
            && await Sections(db, gymId).AnyAsync(w => w.Id != section.Id && w.IsActive && w.Name.ToLower() == lower, ct))
        {
            throw new UserFacingException(SameNameMessage);
        }
    }

    // The section, tracked, on a context opened for changing it.
    private async Task<(BlocwerkDbContext Db, Wall Section, User User)> ManageAsync(Guid sectionId, CancellationToken ct)
    {
        var (db, user) = await OpenAsync(ct);
        try
        {
            TermsGuard.EnsureAccepted(user, kiosk);
            return await GymClimberAccess.OpenAsync(db, sectionId, user.Id, SectionAccess.Manage, ct)
                ? (db, await db.Walls.SingleAsync(w => w.Id == sectionId, ct), user)
                : throw new UnauthorizedAccessException(NotAllowed);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    private async Task<(BlocwerkDbContext Db, User User)> OpenAsync(CancellationToken ct)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "Changing a gym's sections");
        var user = await currentUser.GetCurrentUserAsync();
        var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        return (db, user);
    }
}
