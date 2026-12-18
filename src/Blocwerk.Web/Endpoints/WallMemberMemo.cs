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
/// for <see cref="Remembered"/>, so a member's page of a hundred photos asks the database once, and a "no" for
/// <see cref="Refused"/>, so a stranger over the limit does not cost a query for every refused request. It decides a rate limit
/// only, never access: a member removed a moment ago is merely not counted for that long.
/// </summary>
internal sealed class WallMemberMemo
{
    /// <summary>How long a "yes" is kept.</summary>
    public static readonly TimeSpan Remembered = TimeSpan.FromSeconds(60);

    /// <summary>How long a "no" is kept: long enough that a flood of requests asks the database once, not once each.</summary>
    public static readonly TimeSpan Refused = TimeSpan.FromSeconds(5);

    private const int MaxEntries = 20_000;

    private readonly ConcurrentDictionary<(Guid UserId, Guid WallId), (long Until, bool Member)> answers = new();

    /// <summary>True when the request's user is a member or the owner of <paramref name="wallId"/>.</summary>
    /// <param name="http">The request.</param>
    /// <param name="wallId">The wall being read.</param>
    /// <returns>Whether the caller is one of the wall's people; false when nobody can be resolved.</returns>
    public async Task<bool> IsMemberAsync(HttpContext http, Guid wallId)
    {
        if (http.RequestServices.GetService<ICurrentUserService>() is not { } users
            || http.RequestServices.GetService<RootDbContextFactory>() is not { } contexts
            || await UserIdAsync(users) is not { } userId)
        {
            return false;
        }

        var now = Environment.TickCount64;
        if (answers.TryGetValue((userId, wallId), out var kept) && kept.Until > now)
        {
            return kept.Member;
        }

        await using var db = contexts.CreateDbContext();
        var member = await db.Walls.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(w => w.Id == wallId && (w.OwnerId == userId || w.Members.Any(m => m.UserId == userId)), http.RequestAborted);
        if (answers.Count >= MaxEntries)
        {
            answers.Clear();
        }

        answers[(userId, wallId)] = (now + (long)(member ? Remembered : Refused).TotalMilliseconds, member);
        return member;
    }

    // Who the request is, as the route's own gate resolves it right after this filter (so nothing is resolved here that
    // would not be anyway). Whatever goes wrong, the answer is "nobody": the caller is then counted, and the route itself
    // reports the failure.
    private static async Task<Guid?> UserIdAsync(ICurrentUserService users)
    {
        try
        {
            return (await users.GetCurrentUserAsync()).Id;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }
}
