// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// Whether the signed-in caller is a member (or the owner) of a wall, for <see cref="AnonymousReadRateLimiter"/>: a member
/// reads their own wall unlimited, a signed-in stranger on a public wall is counted like anybody. A "yes" is remembered
/// for <see cref="Remembered"/>, so a member's page of a hundred photos asks the database once. It decides a rate limit
/// only, never access: a member removed a moment ago is merely not counted for that long.
/// </summary>
internal sealed class WallMemberMemo
{
    /// <summary>How long a "yes" is kept.</summary>
    public static readonly TimeSpan Remembered = TimeSpan.FromSeconds(60);

    private const int MaxEntries = 20_000;

    private readonly ConcurrentDictionary<(Guid UserId, Guid WallId), long> members = new();

    /// <summary>True when the request's user is a member or the owner of <paramref name="wallId"/>.</summary>
    /// <param name="http">The request.</param>
    /// <param name="wallId">The wall being read.</param>
    /// <returns>Whether the caller is one of the wall's people; false when nobody can be resolved.</returns>
    public async Task<bool> IsMemberAsync(HttpContext http, Guid wallId)
    {
        if (http.RequestServices.GetService<ICurrentUserService>() is not { } users
            || http.RequestServices.GetService<RootDbContextFactory>() is not { } contexts)
        {
            return false;
        }

        Guid userId;
        try
        {
            userId = (await users.GetCurrentUserAsync()).Id;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }

        var now = Environment.TickCount64;
        if (members.TryGetValue((userId, wallId), out var until) && until > now)
        {
            return true;
        }

        await using var db = contexts.CreateDbContext();
        var member = await db.Walls.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(w => w.Id == wallId && (w.OwnerId == userId || w.Members.Any(m => m.UserId == userId)), http.RequestAborted);
        if (member)
        {
            if (members.Count >= MaxEntries)
            {
                members.Clear();
            }

            members[(userId, wallId)] = now + (long)Remembered.TotalMilliseconds;
        }

        return member;
    }
}
