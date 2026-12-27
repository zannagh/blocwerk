// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Controllers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.State;

/// <summary>
/// The one place a web page asks what somebody may do on a wall it has loaded: their member row and, for a wall in a
/// gym, their role in that gym (<see cref="GymWallAccess"/>). A gym's admin or moderator has no row on its walls, so a
/// page that reads <see cref="Wall.Members"/> alone would treat them as a stranger.
/// </summary>
/// <remarks>
/// It never gives more than <see cref="GymWallAccess.Effective"/>. A home wall costs no query; for a gym's wall the
/// gym role is read, and a failed read throws to the page (it gives no answer in place of one).
/// </remarks>
public sealed class WallStandings(IDbContextFactory<BlocwerkDbContext> contexts)
{
    /// <summary>
    /// The signed-in caller's standing on a wall that was not loaded: one small read instead of the whole wall. Null when
    /// they cannot see it.
    /// </summary>
    public Task<WallCaller?> ReadAsync(Guid wallId, ICurrentUserService currentUser, CancellationToken ct = default) =>
        WallCaller.ReadAsync(contexts, currentUser, wallId, ct);

    /// <summary>The standing of <paramref name="userId"/> on <paramref name="wall"/>, whose members are loaded.</summary>
    public async Task<WallCaller> OfAsync(Wall wall, Guid userId, CancellationToken ct = default)
    {
        var own = WallCaller.Of(wall, userId);
        if (wall.GymId is null)
        {
            return own;
        }

        await using var db = await contexts.CreateDbContextAsync(ct);
        return own with { Role = GymWallAccess.Effective(own.Role, await GymWallAccess.RoleAsync(db, wall.Id, userId, ct)) };
    }
}
