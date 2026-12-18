// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Threading.RateLimiting;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Web.Endpoints.Feed;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// Whether a signed-in caller is counted by <see cref="AnonymousReadRateLimiter"/>: only while the instance runs public
/// walls, only on a wall that is public now (not in update mode), and only when the caller is not one of that wall's
/// people. On any other wall, a share link's and the demo's included, a signed-in caller passes as before.
/// </summary>
/// <remarks>
/// <para>
/// It decides a rate limit, never access, and reads without side effects (<see cref="ReadOnlyCaller"/>). What it learns
/// is remembered: that a wall is public or not, who a principal is, that somebody is a member ("yes", a minute) or is
/// not ("no", a few seconds), each in its own bounded memory, so a flood of one cannot push out another.
/// </para>
/// <para>
/// The lookups themselves are limited per address (<see cref="LookupBurst"/>, then <see cref="LookupsPerSecond"/> a
/// second): a caller who sends a new wall id with every request cannot make the database answer each one. A caller whose
/// lookup budget is used up, or whose address bucket is already empty, is decided from memory alone; what is not
/// remembered then counts.
/// </para>
/// </remarks>
internal sealed class PublicWallStrangers : IDisposable
{
    /// <summary>Lookups one address may cause at once.</summary>
    public const int LookupBurst = 40;

    /// <summary>Lookups one address may cause per second after that.</summary>
    public const int LookupsPerSecond = 4;

    private const int Capacity = 20_000;

    private readonly ExpiringAnswers<Guid, bool> publicWalls = new(Capacity, TimeSpan.FromSeconds(5));
    private readonly ExpiringAnswers<string, Guid?> identities = new(Capacity, TimeSpan.FromSeconds(60));
    private readonly ExpiringAnswers<(Guid UserId, Guid WallId), bool> members = new(Capacity, TimeSpan.FromSeconds(60));
    private readonly ExpiringAnswers<(Guid UserId, Guid WallId), bool> strangers = new(Capacity, TimeSpan.FromSeconds(5));

    private readonly PartitionedRateLimiter<string> lookups = PartitionedRateLimiter.Create<string, string>(
        address => RateLimitPartition.GetTokenBucketLimiter(
            address,
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = LookupBurst,
                TokensPerPeriod = LookupsPerSecond,
                ReplenishmentPeriod = TimeSpan.FromSeconds(1),
                QueueLimit = 0,
                AutoReplenishment = true,
            }));

    /// <summary>True when the signed-in caller of <paramref name="http"/> is to be counted like a caller with nothing.</summary>
    /// <param name="http">The request.</param>
    /// <param name="mayLookUp">False when the caller's address bucket is empty already: decide from memory alone.</param>
    /// <returns>Whether to count the request.</returns>
    public async Task<bool> CountsAsync(HttpContext http, bool mayLookUp)
    {
        var services = http.RequestServices;
        if (services?.GetService<PublicWallsSwitch>() is not { Enabled: true }
            || !Guid.TryParse(http.Request.RouteValues["wallId"]?.ToString(), out var wallId)
            || services.GetService<RootDbContextFactory>() is not { } contexts
            || services.GetService<PublicOnlyDbContextFactory>() is not { } publicReads)
        {
            return false;
        }

        var address = http.Connection.RemoteIpAddress;
        Func<bool> budget = () => mayLookUp && TakeLookup(address);
        if (await IsPublicAsync(publicReads, wallId, budget, http.RequestAborted) is not { } isPublic)
        {
            return true;
        }

        return isPublic && !await IsMemberAsync(contexts, http, wallId, budget);
    }

    /// <inheritdoc />
    public void Dispose() => lookups.Dispose();

    // Null when it is not remembered and may not be looked up.
    private async Task<bool?> IsPublicAsync(PublicOnlyDbContextFactory publicReads, Guid wallId, Func<bool> budget, CancellationToken ct)
    {
        if (publicWalls.TryGet(wallId, out var known))
        {
            return known;
        }

        if (!budget())
        {
            return null;
        }

        await using var db = publicReads.CreateDbContext();
        var isPublic = (await PublicWalls.GrantAsync(db, wallId, ct)).Kind == WallReadGrantKind.Public;
        publicWalls.Set(wallId, isPublic);
        return isPublic;
    }

    // False also when the caller cannot be named or the answer may not be looked up: they are counted then.
    private async Task<bool> IsMemberAsync(RootDbContextFactory contexts, HttpContext http, Guid wallId, Func<bool> budget)
    {
        if (await UserIdAsync(contexts, http, budget) is not { } userId)
        {
            return false;
        }

        if (members.TryGet((userId, wallId), out _))
        {
            return true;
        }

        if (strangers.TryGet((userId, wallId), out _) || !budget())
        {
            return false;
        }

        await using var db = contexts.CreateDbContext();
        var member = await db.Walls.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(w => w.Id == wallId && (w.OwnerId == userId || w.Members.Any(m => m.UserId == userId)), http.RequestAborted);
        (member ? members : strangers).Set((userId, wallId), true);
        return member;
    }

    private async Task<Guid?> UserIdAsync(RootDbContextFactory contexts, HttpContext http, Func<bool> budget)
    {
        if (ReadOnlyCaller.ClaimedUserId(http.User) is { } claimed)
        {
            return claimed;
        }

        var key = ReadOnlyCaller.IdentityKey(http.User);
        if (identities.TryGet(key, out var known))
        {
            return known;
        }

        if (!budget())
        {
            return null;
        }

        await using var db = contexts.CreateDbContext();
        var userId = await ReadOnlyCaller.UserIdAsync(http.User, db, http.RequestAborted);
        identities.Set(key, userId);
        return userId;
    }

    // One address's permission to cause a lookup, asked for only when memory has no answer.
    private bool TakeLookup(IPAddress? address)
    {
        using var lease = lookups.AttemptAcquire(FeedAddress.PartitionOf(address));
        return lease.IsAcquired;
    }
}
