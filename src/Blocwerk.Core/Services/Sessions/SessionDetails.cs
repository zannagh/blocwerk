// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms.Removal;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.Sessions;

/// <summary>Fills what a session shows beside its row: its project and when inactivity would close it.</summary>
internal static class SessionDetails
{
    /// <summary>
    /// Puts the session's wall (without its photos) or its gym's name on the row; either may be gone or out of the
    /// caller's sight. Only the name is read: a gym row on a tracked session would be saved with it.
    /// </summary>
    public static async Task PlaceAsync(BlocwerkDbContext db, ClimbingSession session, CancellationToken ct = default)
    {
        session.Wall = session.WallId is { } wallId ? await db.Walls.Where(w => w.Id == wallId).WithoutPhotos().FirstOrDefaultAsync(ct) : null;
        session.GymName = await GymNameAsync(db, session, ct);
    }

    /// <summary>
    /// The gym's name on the caller's own session, also of a deleted gym: what they logged keeps saying where, unless the
    /// names went with it. For a session of the caller's own only.
    /// </summary>
    public static async Task<string?> GymNameAsync(BlocwerkDbContext db, ClimbingSession session, CancellationToken ct = default) =>
        session.GymId is { } gymId
            ? await db.Gyms.IgnoreQueryFilters([BlocwerkDbContext.RemovedGymsFilter])
                .Where(g => g.Id == gymId && (g.RemovedAt == null || g.Name != GymRemovalNames.Gym))
                .Select(g => g.Name).FirstOrDefaultAsync(ct)
            : null;

    public static async Task FillAsync(BlocwerkDbContext db, ClimbingSession session, DateTimeOffset now, CancellationToken ct = default)
    {
        session.ClosesAt = session.EndedAt is null ? await SessionClosing.ClosesAtAsync(db, session, now, ct) : null;
        session.Project = session.ProjectBoulderId is { } boulderId
            ? await ReadableAsync(db, session.WallId, boulderId, ct)
            : null;
    }

    /// <summary>The boulder as a project, or null when it is archived, on another wall or not the caller's to read.</summary>
    public static Task<SessionProject?> ReadableAsync(BlocwerkDbContext db, Guid? wallId, Guid boulderId, CancellationToken ct = default) =>
        db.Boulders
            .Where(b => b.Id == boulderId && b.WallId == wallId && !b.IsArchived && db.Walls.Any(w => w.Id == b.WallId))
            .Select(b => new SessionProject(b.Id, b.WallId, b.Name, b.Grade, b.LapGrades))
            .FirstOrDefaultAsync(ct);
}
