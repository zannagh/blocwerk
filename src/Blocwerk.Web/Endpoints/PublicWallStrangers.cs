// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Threading.RateLimiting;
using Blocwerk.Authentication.Endpoints;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// Whether a signed-in caller is counted by <see cref="AnonymousReadRateLimiter"/>: only while the instance runs public
/// walls, only on a wall that is public now (not in update mode), and only when the caller is not shown to be one of that
/// wall's people. On any other wall, a share link's and the demo's included, a signed-in caller passes as before.
/// </summary>
/// <remarks>
/// <para>
/// It decides a rate limit, never access, and reads without side effects (<see cref="ReadOnlyCaller"/>). Whether a wall
/// is public comes from one shared set (<see cref="PublicWallSet"/>), refreshed by one query every few seconds, so a
/// made-up wall id costs nothing and is simply not public. Who a principal is, that somebody is a member ("yes", a
/// minute) or is not ("no", half a minute), is remembered, each in its own bounded memory.
/// </para>
/// <para>
/// The membership lookups are limited per address (<see cref="LookupBurst"/>, then <see cref="LookupsPerSecond"/> a
/// second), and with the address bucket empty none is made. On a public wall a caller who is neither remembered as a
/// member nor can be looked up is counted. The accepted price: a member of a public wall whose member memory expired,
/// behind an address whose lookup budget somebody else used up, is counted there (and still served while the address
/// bucket has permits). Members of a wall that is not public are never counted: the wall is not in the set.
/// </para>
/// </remarks>
/// <param name="publicRefresh">How old the set of public walls may be; five seconds unless a test says otherwise.</param>
/// <param name="lookupBurst">Lookups one address may cause at once.</param>
/// <param name="lookupPeriod">The period after which one address gets <see cref="LookupsPerSecond"/> more.</param>
internal sealed class PublicWallStrangers(TimeSpan? publicRefresh = null, int lookupBurst = PublicWallStrangers.LookupBurst, TimeSpan? lookupPeriod = null)
    : IDisposable
{
    /// <summary>Lookups one address may cause at once.</summary>
    public const int LookupBurst = 40;

    /// <summary>Lookups one address may cause per second after that.</summary>
    public const int LookupsPerSecond = 4;

    private const int Capacity = 20_000;

    private int lookupsTaken;

    private readonly PublicWallSet publicWalls = new(publicRefresh ?? PublicWallSet.DefaultRefresh);
    private readonly ExpiringAnswers<string, Guid?> identities = new(Capacity, TimeSpan.FromSeconds(60));
    private readonly ExpiringAnswers<(Guid UserId, Guid WallId), bool> members = new(Capacity, TimeSpan.FromSeconds(60));
    private readonly ExpiringAnswers<(Guid UserId, Guid WallId), bool> strangers = new(Capacity, TimeSpan.FromSeconds(30));

    private readonly PartitionedRateLimiter<string> lookups = PartitionedRateLimiter.Create<string, string>(
        address => RateLimitPartition.GetTokenBucketLimiter(
            address,
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = lookupBurst,
                TokensPerPeriod = LookupsPerSecond,
                ReplenishmentPeriod = lookupPeriod ?? TimeSpan.FromSeconds(1),
                QueueLimit = 0,
                AutoReplenishment = true,
            }));

    /// <summary>True when the signed-in caller of <paramref name="http"/> is to be counted like a caller with nothing.</summary>
    /// <param name="http">The request.</param>
    /// <param name="hasPermits">Whether the caller's address bucket still has permits; asked only while the switch is on.</param>
    /// <returns>Whether to count the request.</returns>
    public async Task<bool> CountsAsync(HttpContext http, Func<bool> hasPermits)
    {
        var services = http.RequestServices;
        if (services?.GetService<PublicWallsSwitch>() is not { Enabled: true }
            || !Guid.TryParse(http.Request.RouteValues["wallId"]?.ToString(), out var wallId)
            || services.GetService<RootDbContextFactory>() is not { } contexts
            || services.GetService<PublicOnlyDbContextFactory>() is not { } publicReads)
        {
            return false;
        }

        // Somebody remembered as one of the wall's people is never counted, whatever else is known or not: this is
        // asked first and costs nothing.
        var userId = ReadOnlyCaller.ClaimedUserId(http.User) ?? RememberedUserId(http);
        if (userId is { } known && members.TryGet((known, wallId), out _))
        {
            return false;
        }

        // A wall that is not public now is decided from the shared set, which costs no per-address lookup: a made-up
        // wall id buys nothing. Only the membership question takes from the address's lookup budget, and with the
        // address bucket empty nothing is looked up at all.
        // Not known yet (no refresh has succeeded since the start) counts, as a public wall would.
        if (await publicWalls.ContainsAsync(publicReads, wallId) is false)
        {
            return false;
        }

        var address = http.Connection.RemoteIpAddress;
        var mayLookUp = hasPermits();
        Func<bool> budget = () => mayLookUp && TakeLookup(address);

        // On a public wall, whoever cannot be shown to be one of its people is counted.
        return await IsStrangerAsync(contexts, http, wallId, budget) is not false;
    }

    /// <summary>Gets how many lookups have been taken from the per-address budgets (for tests).</summary>
    internal int LookupsTaken => Volatile.Read(ref lookupsTaken);

    /// <inheritdoc />
    public void Dispose() => lookups.Dispose();

    // True for a caller known not to be one of the wall's people (nobody the principal names, or no live member), false
    // for a member, null when it is neither remembered nor may be looked up.
    private async Task<bool?> IsStrangerAsync(RootDbContextFactory contexts, HttpContext http, Guid wallId, Func<bool> budget)
    {
        var (resolved, userId) = await UserIdAsync(contexts, http, budget);
        if (!resolved)
        {
            return null;
        }

        if (userId is not { } id || strangers.TryGet((id, wallId), out _))
        {
            return true;
        }

        if (members.TryGet((id, wallId), out _))
        {
            return false;
        }

        if (!budget())
        {
            return null;
        }

        // A member is somebody who may still sign in: an erased or suspended account is nobody to the wall's gate too.
        await using var db = contexts.CreateDbContext();
        var member = await db.Walls.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(
                w => w.Id == wallId && w.Kind == WallKind.Board
                    && (w.OwnerId == id || w.Members.Any(m => m.UserId == id))
                    && db.Users.Any(u => u.Id == id && u.DeletedAt == null && u.SuspendedAt == null),
                http.RequestAborted);
        (member ? members : strangers).Set((id, wallId), true);
        return !member;
    }

    private Guid? RememberedUserId(HttpContext http) =>
        identities.TryGet(ReadOnlyCaller.IdentityKey(http.User), out var known) ? known : null;

    // Whether the principal could be resolved (from its claim, from memory or by a lookup), and to whom.
    private async Task<(bool Resolved, Guid? UserId)> UserIdAsync(RootDbContextFactory contexts, HttpContext http, Func<bool> budget)
    {
        if (ReadOnlyCaller.ClaimedUserId(http.User) is { } claimed)
        {
            return (true, claimed);
        }

        var key = ReadOnlyCaller.IdentityKey(http.User);
        if (identities.TryGet(key, out var known))
        {
            return (true, known);
        }

        if (!budget())
        {
            return (false, null);
        }

        await using var db = contexts.CreateDbContext();
        var userId = await ReadOnlyCaller.UserIdAsync(http.User, db, http.RequestAborted);
        identities.Set(key, userId);
        return (true, userId);
    }

    // One address's permission to cause a lookup, asked for only when memory has no answer.
    private bool TakeLookup(IPAddress? address)
    {
        using var lease = lookups.AttemptAcquire(FeedAddress.PartitionOf(address));
        if (lease.IsAcquired)
        {
            Interlocked.Increment(ref lookupsTaken);
        }

        return lease.IsAcquired;
    }
}
