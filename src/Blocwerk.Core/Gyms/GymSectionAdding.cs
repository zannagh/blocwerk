// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// How a section comes to be, for whoever adds one. The caller holds the gym's lock (<see cref="GymRoleLock"/>), sees that
/// the name is free, saves and commits.
/// </summary>
internal static class GymSectionAdding
{
    /// <summary>A new section, opened on the context and not tracked yet.</summary>
    public static async Task<Wall> PrepareAsync(BlocwerkDbContext db, Guid gymId, Guid sectionId, string name, Guid userId, CancellationToken ct)
    {
        var owner = await db.Gyms.IgnoreQueryFilters().Where(g => g.Id == gymId).Select(g => (Guid?)g.OwnerId).FirstOrDefaultAsync(ct);

        // In update mode for good, for a version from before sections (BlocwerkDbContext.SectionInUpdateModeConstraint).
        var section = new Wall { Id = sectionId, Name = name, Kind = WallKind.Section, GymId = gymId, OwnerId = owner ?? Guid.Empty, UnderMaintenance = true };
        if (owner is null || !await GymClimberAccess.OpenNewAsync(db, section, userId, ct))
        {
            throw new UnauthorizedAccessException(GymSectionService.NotAllowed);
        }

        if (await db.Walls.IgnoreQueryFilters().CountAsync(w => w.GymId == gymId && w.Kind == WallKind.Section, ct) >= GymSectionService.MaxPerGym)
        {
            throw new UserFacingException(GymSectionService.LimitMessage);
        }

        return section;
    }

    /// <summary>Tracks the section and its line in the gym's log.</summary>
    public static void Add(BlocwerkDbContext db, Wall section, User actor)
    {
        db.Walls.Add(section);
        GymSectionService.Log(db, section, actor, GymLogType.SectionAdded);
    }
}
