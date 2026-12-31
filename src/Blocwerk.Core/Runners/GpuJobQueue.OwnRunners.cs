// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Runners;

/// <summary>Which runners are a wall's own: the ones made for it, and the ones made for its gym.</summary>
public sealed partial class GpuJobQueue
{
    /// <summary>
    /// The own runner-to-wall pairs that count. A wall's runner: the runner is active and its owner still administers the wall
    /// (owner, admin member or admin of the wall's gym), so a runner kept on a wall its owner lost admin rights to never sees
    /// that wall's photos. A gym's runner: every wall of the gym, sections included, while its owner is an admin of the gym.
    /// </summary>
    internal IQueryable<ServingRunner> Assignments(BlocwerkDbContext db)
    {
        var active = ActiveRunners(db);
        return from w in db.Walls.IgnoreQueryFilters()
               from r in active
               where (db.GpuRunnerWalls.Any(rw => rw.RunnerId == r.Id && rw.WallId == w.Id)
                      && ((w.Kind == WallKind.Board && (w.OwnerId == r.OwnerUserId
                              || db.GymMembers.IgnoreQueryFilters().Any(g => g.GymId == w.GymId && g.UserId == r.OwnerUserId && g.Role == GymRole.Admin)))
                          || db.WallMembers.Any(m => m.WallId == w.Id && m.UserId == r.OwnerUserId && m.Role == WallRole.Admin)))
                     || (db.GpuRunnerGyms.Any(rg => rg.RunnerId == r.Id && rg.GymId == w.GymId)
                         && db.GymMembers.IgnoreQueryFilters().Any(g => g.GymId == w.GymId && g.UserId == r.OwnerUserId && g.Role == GymRole.Admin))
               select new ServingRunner { WallId = w.Id, RunnerId = r.Id, Runner = r };
    }
}
