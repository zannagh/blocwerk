// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using System.Security.Claims;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Authentication.Services;

/// <summary>
/// Whether a browser session still counts: asked for every request that carries a session cookie
/// (<see cref="BrowserSessionValidator"/>) and for every click on an open page. API keys and linked apps never come here.
/// </summary>
/// <param name="states">The accounts' states.</param>
/// <param name="contexts">Contexts to find the account of a provider session with.</param>
/// <param name="clock">The app's clock.</param>
/// <param name="logger">Says when the check itself could not run.</param>
public sealed class BrowserSessionCheck(
    IAccountSessionStates states, RootDbContextFactory contexts, TimeProvider clock, ILogger<BrowserSessionCheck> logger)
{
    // Past this many sessions the memory starts over, so it cannot grow without end.
    private const int MostKept = 10_000;

    // Whose account a session without an account id is. Only found ones: a first sign-in has no account yet.
    private readonly ConcurrentDictionary<string, (Guid UserId, DateTimeOffset Until)> owners = new();

    /// <summary>The verdict on <paramref name="principal"/>. When the database does not answer, the session stays.</summary>
    /// <param name="principal">A signed-in browser session.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The verdict.</returns>
    public async Task<BrowserSessionVerdict> JudgeAsync(ClaimsPrincipal principal, CancellationToken ct = default)
    {
        try
        {
            return ReadOnlyCaller.ClaimedUserId(principal) is { } claimed
                ? Judge(principal, await states.OfAsync(claimed, ct))
                : await JudgeWithoutAccountIdAsync(principal, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The browser gave up on the request; nobody reads the answer.
            return BrowserSessionVerdict.Live;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not check a browser session; it stays signed in");
            return BrowserSessionVerdict.Live;
        }
    }

    private static BrowserSessionVerdict Judge(ClaimsPrincipal principal, AccountSessionState? state)
    {
        if (state is not { MaySignIn: true })
        {
            return BrowserSessionVerdict.AccountGone;
        }

        return state.SessionsEndedAt is { } ended && !BrowserSessionStart.IsAfter(principal, ended)
            ? BrowserSessionVerdict.Ended
            : BrowserSessionVerdict.Live;
    }

    // A provider's session, or an old one. No account found is not a refusal: a person's first sign-in has its cookie
    // before the account is created, on the next request, by CurrentUserService. It also refuses who has none.
    private async Task<BrowserSessionVerdict> JudgeWithoutAccountIdAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        var key = ReadOnlyCaller.IdentityKey(principal);
        if (owners.TryGetValue(key, out var kept) && kept.Until > clock.GetUtcNow()
            && await states.OfAsync(kept.UserId, ct) is { } known)
        {
            return Judge(principal, known);
        }

        // Nothing kept, or the kept account was merged into another one: look who it is now.
        await using var db = contexts.CreateDbContext();
        if (await ReadOnlyCaller.UserIdAsync(principal, db, ct) is not { } userId)
        {
            return BrowserSessionVerdict.Live;
        }

        if (owners.Count >= MostKept)
        {
            owners.Clear();
        }

        owners[key] = (userId, clock.GetUtcNow() + AccountSessionStates.Kept);
        return Judge(principal, await states.OfAsync(userId, ct));
    }
}
