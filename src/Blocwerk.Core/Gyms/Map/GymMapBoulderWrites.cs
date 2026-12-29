// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms.Map;

/// <summary>What publishing does to sections that are removed and to their boulders, in the caller's transaction.</summary>
internal static class GymMapBoulderWrites
{
    /// <summary>
    /// Holds the sections and then their boulders until the transaction ends, after the gym's lock. A boulder being added
    /// waits for the section's row and one being archived, edited or brought back for its own, and whoever came first is
    /// waited for. SQLite lets one writer at a time through anyway.
    /// </summary>
    public static async Task LockAsync(BlocwerkDbContext db, IReadOnlyList<Guid> sectionIds, CancellationToken ct)
    {
        if (!db.Database.IsNpgsql())
        {
            return;
        }

        var ids = sectionIds.ToArray();
        await db.Database.ExecuteSqlRawAsync("SELECT 1 FROM \"Walls\" WHERE \"Id\" = ANY({0}) ORDER BY \"Id\" FOR UPDATE", [ids], ct);
        await db.Database.ExecuteSqlRawAsync(
            "SELECT 1 FROM \"Boulders\" WHERE \"WallId\" = ANY({0}) ORDER BY \"Id\" FOR NO KEY UPDATE", [ids], ct);
    }

    /// <summary>How many boulders stand in each section the map removes.</summary>
    public static async Task<Dictionary<Guid, int>> StandingAsync(BlocwerkDbContext db, GymMapDocument map, CancellationToken ct)
    {
        var ids = (map.Removed ?? []).Select(r => r.SectionId).ToList();
        return await db.Boulders.IgnoreQueryFilters()
            .Where(b => ids.Contains(b.WallId) && !b.IsArchived)
            .GroupBy(b => b.WallId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, ct);
    }

    /// <summary>
    /// Closes the removed sections and moves or archives their boulders. Every other boulder keeps its place, also one that is
    /// outside its section now: nobody is shown it, and it counts again when an earlier version is published.
    /// </summary>
    public static async Task ApplyAsync(
        BlocwerkDbContext db, Guid gymId, GymMapDocument map, User user, CancellationToken ct)
    {
        var removals = map.Removed ?? [];
        if (removals.Count == 0)
        {
            return;
        }

        var ids = Touched(map);
        var boulders = await db.Boulders.IgnoreQueryFilters()
            .Where(b => ids.Contains(b.WallId) && !b.IsArchived)
            .ToListAsync(ct);
        EnsureRoom(boulders, removals);

        // All are closed first: a context has one section open, and a save with boulders of another one in it is refused.
        var closed = new List<(GymMapRemoval Removal, string Name)>();
        foreach (var removal in removals)
        {
            closed.Add((removal, (await CloseAsync(db, removal.SectionId, user, ct)).Name));
        }

        // One time for all and for each section's entry: by it they are found again when such a reset is undone.
        var now = DateTimeOffset.UtcNow;
        foreach (var (removal, name) in closed)
        {
            var standing = boulders.Where(b => b.WallId == removal.SectionId && !b.IsArchived).ToList();
            Take(standing, removal.MoveTo, now);
            if (removal.MoveTo is null && standing.Count > 0)
            {
                var details = $"{standing.Count} boulders in {name}";
                db.GymLog.Add(new GymLogEntry { GymId = gymId, ActorId = user.Id, Type = GymLogType.SectionReset, Details = details, Timestamp = now });
            }
        }

        await SaveAcrossSectionsAsync(db, ct);
    }

    /// <summary>The sections a removal closes or sends boulders to.</summary>
    public static List<Guid> Touched(GymMapDocument map) =>
        (map.Removed ?? []).SelectMany(r => new[] { r.SectionId, r.MoveTo }).OfType<Guid>().Distinct().ToList();

    private static void EnsureRoom(List<Boulder> boulders, IReadOnlyList<GymMapRemoval> removals)
    {
        int Standing(Guid id) => boulders.Count(b => b.WallId == id && !b.IsArchived);
        foreach (var target in removals.Where(r => r.MoveTo is not null).GroupBy(r => r.MoveTo!.Value))
        {
            var moving = target.Sum(r => Standing(r.SectionId));
            if (moving > 0 && Standing(target.Key) + moving > SectionBoulderService.MaxStanding)
            {
                throw new UserFacingException(GymMapService.TooManyBouldersMessage);
            }
        }
    }

    private static async Task<Wall> CloseAsync(BlocwerkDbContext db, Guid sectionId, User user, CancellationToken ct)
    {
        if (!await GymClimberAccess.OpenAsync(db, sectionId, user.Id, SectionAccess.Manage, ct))
        {
            throw new UnauthorizedAccessException(GymMapService.NotAllowed);
        }

        var section = await db.Walls.SingleAsync(w => w.Id == sectionId, ct);
        section.IsActive = false;
        GymSectionService.Log(db, section, user, GymLogType.SectionArchived);
        await db.SaveChangesAsync(ct);
        return section;
    }

    // A place is one of the section it was tapped in, so a boulder that moves leaves it behind.
    private static void Take(List<Boulder> standing, Guid? moveTo, DateTimeOffset now)
    {
        foreach (var boulder in standing)
        {
            if (moveTo is { } target)
            {
                (boulder.WallId, boulder.PlanX, boulder.PlanY) = (target, null, null);
            }
            else
            {
                (boulder.IsArchived, boulder.ArchivedAt) = (true, now);
            }
        }
    }

    // A context opens one section, and a boulder that moves belongs to two. Who may was asked for the whole gym, after its
    // lock, so this one save passes the second lock as an erasure or a moderation does.
    internal static async Task SaveAcrossSectionsAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        db.GuestWritesAllowed = true;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            db.GuestWritesAllowed = false;
        }
    }
}
