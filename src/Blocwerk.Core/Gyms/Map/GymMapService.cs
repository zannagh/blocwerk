// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms.Map;

/// <inheritdoc />
public sealed partial class GymMapService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ILogger<GymMapService> logger,
    IKioskContext? kiosk = null) : IGymMapService
{
    /// <summary>The most versions a gym keeps.</summary>
    public const int MaxVersions = 50;

    public const string NotAllowed = "Only the gym's admins and moderators can change its map.";

    /// <summary>The refusal of a section id that stands for something else; it does not say for what.</summary>
    public const string SectionMessage = "A section on the map can't be used. Take it off the map and try again.";

    public const string ClosedTargetMessage = "The section the boulders should go to is closed. Pick another one.";

    public const string TooManyBouldersMessage = "That section can't take so many boulders. Archive some of them, or pick another section.";

    public const string NothingChangedMessage = "Nothing has changed since the last version.";

    public const string NoVersionMessage = "That version is no longer there.";

    /// <inheritdoc />
    public async Task<GymMapDocument?> PublishedAsync(Guid gymId, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync(ct);
        await using var held = db;
        if (!await GymClimberAccess.MayReadAsync(db, gymId, user.Id, ct))
        {
            return null;
        }

        var number = (await GymMapReads.PlanAsync(db, gymId, ct))?.PublishedNumber;
        var map = await GymMapReads.VersionAsync(db, gymId, number, ct);
        return map is null ? null : (await GymMapGymSections.LoadAsync(db, gymId, ct)).AsRead(map);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GymMapVersion>> VersionsAsync(Guid gymId, CancellationToken ct = default)
    {
        var (db, _) = await OpenForPeopleAsync(gymId, ct);
        await using var held = db;
        var current = (await GymMapReads.PlanAsync(db, gymId, ct))?.PublishedNumber;
        var rows = await db.GymPlanVersions.Where(v => v.GymId == gymId).OrderByDescending(v => v.Number)
            .Select(v => new { v.Number, v.PublishedAt, v.PublishedById, v.Summary })
            .ToListAsync(ct);
        var names = await GymMapReads.NamesAsync(db, gymId, rows.Select(r => r.PublishedById), ct);
        return [.. rows.Select(r => new GymMapVersion(
            r.Number, r.PublishedAt, r.PublishedById is { } id ? names.GetValueOrDefault(id) : null, r.Summary, r.Number == current))];
    }

    /// <inheritdoc />
    public async Task<GymMapOldVersion?> VersionAsync(Guid gymId, int number, CancellationToken ct = default)
    {
        var (db, _) = await OpenForPeopleAsync(gymId, ct);
        await using var held = db;
        var map = await GymMapReads.VersionAsync(db, gymId, number, ct);
        return map is null ? null : (await GymMapGymSections.LoadAsync(db, gymId, ct)).AsVersion(map);
    }

    private async Task<(BlocwerkDbContext Db, User User)> OpenAsync(CancellationToken ct)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "A gym's map");
        var user = await currentUser.GetCurrentUserAsync();
        var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        return (db, user);
    }

    private async Task<(BlocwerkDbContext Db, User User)> OpenForPeopleAsync(Guid gymId, CancellationToken ct)
    {
        var (db, user) = await OpenAsync(ct);
        try
        {
            return await GymClimberAccess.RunsGymAsync(db, gymId, user.Id, ct)
                ? (db, user)
                : throw new UnauthorizedAccessException(NotAllowed);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    // One change after the other, with those of roles and sections; the role is asked about after the lock.
    private async Task<GymMapWrite> WriteAsync(Guid gymId, CancellationToken ct)
    {
        var (db, user) = await OpenAsync(ct);
        IDbContextTransaction? transaction = null;
        try
        {
            TermsGuard.EnsureAccepted(user, kiosk);
            transaction = await db.Database.BeginTransactionAsync(ct);
            await GymRoleLock.TakeAsync(db, [gymId], ct);
            if (!await GymClimberAccess.RunsGymAsync(db, gymId, user.Id, ct))
            {
                throw new UnauthorizedAccessException(NotAllowed);
            }

            var plan = await GymMapReads.PlanAsync(db, gymId, ct) ?? new GymPlan { GymId = gymId };
            return new GymMapWrite(db, transaction, user, plan);
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }

            await db.DisposeAsync();
            throw;
        }
    }
}
