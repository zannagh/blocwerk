// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Authentication.Apple;

/// <summary>Withdraws at Apple every kept token whose link is gone, then deletes it.</summary>
/// <remarks>
/// The rule is the row itself: an <see cref="AppleGrant"/> without its <see cref="AppleLink"/> is to be withdrawn. So
/// nothing that removes a link has to call Apple, a deletion never waits for Apple, and a restart loses nothing.
/// </remarks>
public sealed class AppleGrantWithdrawal(
    IDbContextFactory<BlocwerkDbContext> contexts,
    AppleGrantProtector protector,
    AppleTokenClient tokens,
    ILogger<AppleGrantWithdrawal> logger,
    TimeProvider? clock = null)
{
    /// <summary>How long a link has to be missing before its token is withdrawn: a link just being made is not gone.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromMinutes(5);

    /// <summary>After this long without success the token is deleted all the same, as the privacy page says.</summary>
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromDays(30);

    private const int BatchSize = 50;

    private static readonly TimeSpan LongestWait = TimeSpan.FromDays(1);

    /// <summary>One pass; returns how many tokens it withdrew.</summary>
    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = Guid.Empty;
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        await MarkAsync(db, now, ct);

        var givenUp = now - GiveUpAfter;
        var due = await db.AppleGrants.AsNoTracking()
            .Where(g => g.OrphanedAt != null && (g.NextTryAt <= now || g.OrphanedAt <= givenUp))
            .OrderBy(g => g.NextTryAt)
            .Take(BatchSize)
            .ToListAsync(ct);
        var withdrawn = 0;
        foreach (var grant in due)
        {
            withdrawn += await HandleAsync(db, grant, now, ct) ? 1 : 0;
        }

        return withdrawn;
    }

    /// <summary>Notes which links went since the last pass, and takes the note back where the link is there after all.</summary>
    private static async Task MarkAsync(BlocwerkDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        await db.AppleGrants.Where(g => g.OrphanedAt != null && db.AppleLinks.Any(l => l.Id == g.LinkId))
            .ExecuteUpdateAsync(
                s => s.SetProperty(g => g.OrphanedAt, (DateTimeOffset?)null)
                    .SetProperty(g => g.NextTryAt, (DateTimeOffset?)null)
                    .SetProperty(g => g.Attempts, 0),
                ct);
        var first = now + Grace;
        await db.AppleGrants.Where(g => g.OrphanedAt == null && !db.AppleLinks.Any(l => l.Id == g.LinkId))
            .ExecuteUpdateAsync(
                s => s.SetProperty(g => g.OrphanedAt, (DateTimeOffset?)now).SetProperty(g => g.NextTryAt, (DateTimeOffset?)first),
                ct);
    }

    private async Task<bool> HandleAsync(BlocwerkDbContext db, AppleGrant grant, DateTimeOffset now, CancellationToken ct)
    {
        if (protector.Unprotect(grant.Protected) is not { } kept)
        {
            logger.LogWarning("An Apple token can no longer be read and was deleted without being withdrawn");
            await DeleteAsync(db, grant, ct);
            return false;
        }

        // Linked again meanwhile, to this account or another: withdrawing the old token could end that sign-in too.
        if (await db.AppleLinks.AnyAsync(l => l.Subject == kept.Subject, ct))
        {
            await DeleteAsync(db, grant, ct);
            return false;
        }

        if (now - grant.OrphanedAt >= GiveUpAfter)
        {
            logger.LogWarning("Apple did not take a token back within {Days} days; it was deleted", GiveUpAfter.TotalDays);
            await DeleteAsync(db, grant, ct);
            return false;
        }

        if (await tokens.RevokeAsync(kept.RefreshToken, grant.ClientId, ct))
        {
            await DeleteAsync(db, grant, ct);
            return true;
        }

        var next = now + Wait(grant.Attempts);
        await db.AppleGrants.Where(g => g.Id == grant.Id)
            .ExecuteUpdateAsync(
                s => s.SetProperty(g => g.Attempts, g => g.Attempts + 1).SetProperty(g => g.NextTryAt, (DateTimeOffset?)next),
                ct);
        return false;
    }

    private static Task DeleteAsync(BlocwerkDbContext db, AppleGrant grant, CancellationToken ct) =>
        db.AppleGrants.Where(g => g.Id == grant.Id).ExecuteDeleteAsync(ct);

    /// <summary>10 minutes, then twice as long each time, at most a day.</summary>
    private static TimeSpan Wait(int attempts)
    {
        var wait = TimeSpan.FromMinutes(10 * Math.Pow(2, Math.Min(attempts, 10)));
        return wait < LongestWait ? wait : LongestWait;
    }
}
