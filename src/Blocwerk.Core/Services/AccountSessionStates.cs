// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Core.Data;
using Blocwerk.Core.Demo;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <inheritdoc />
public sealed class AccountSessionStates(RootDbContextFactory contexts, TimeProvider clock) : IAccountSessionStates
{
    /// <summary>How long an answer is kept.</summary>
    public static readonly TimeSpan Kept = TimeSpan.FromSeconds(30);

    // Past this many accounts the memory starts over, so it cannot grow without end.
    private const int MostKept = 10_000;

    private readonly ConcurrentDictionary<Guid, (AccountSessionState State, DateTimeOffset Until)> memory = new();
    private long forgotten;

    /// <inheritdoc />
    public async Task<AccountSessionState?> OfAsync(Guid userId, CancellationToken ct = default)
    {
        if (memory.TryGetValue(userId, out var kept) && kept.Until > clock.GetUtcNow())
        {
            return kept.State;
        }

        var before = Interlocked.Read(ref forgotten);
        await using var db = contexts.CreateDbContext();
        var row = await db.Users.IgnoreQueryFilters().AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new { u.Identifier, u.DeletedAt, u.SuspendedAt, u.SessionsEndedAt })
            .FirstOrDefaultAsync(ct);
        if (row is null)
        {
            return null;
        }

        var live = row.DeletedAt is null && row.SuspendedAt is null && !GhostUser.Is(userId) && !DemoUsers.IsDemoIdentifier(row.Identifier);
        var state = new AccountSessionState(live, row.SessionsEndedAt);

        // Something was forgotten while this was read: it may be this account's old state, so it is not kept.
        if (before == Interlocked.Read(ref forgotten))
        {
            Keep(userId, state);
        }

        return state;
    }

    /// <inheritdoc />
    public void Forget(Guid userId)
    {
        Interlocked.Increment(ref forgotten);
        memory.TryRemove(userId, out _);
    }

    private void Keep(Guid userId, AccountSessionState state)
    {
        if (memory.Count >= MostKept)
        {
            memory.Clear();
        }

        memory[userId] = (state, clock.GetUtcNow() + Kept);
    }
}
