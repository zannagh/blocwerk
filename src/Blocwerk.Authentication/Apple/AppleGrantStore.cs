// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.AppleSignIn;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Authentication.Apple;

/// <summary>Keeps Apple's refresh token of a linked Apple ID, so <see cref="AppleGrantWithdrawal"/> can withdraw it later.</summary>
public sealed class AppleGrantStore(
    IDbContextFactory<BlocwerkDbContext> contexts,
    AppleGrantProtector protector,
    AppleSignInSettings apps,
    ILogger<AppleGrantStore> logger,
    TimeProvider? clock = null)
{
    /// <summary>
    /// Keeps <paramref name="refreshToken"/>, given to <paramref name="clientId"/>, in place of the one before, when
    /// <paramref name="subject"/> is linked to an account; otherwise keeps nothing. Never throws for a failed save: the
    /// sign-in it belongs to goes on.
    /// </summary>
    public async Task KeepAsync(string subject, string clientId, string? refreshToken, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(refreshToken))
        {
            return;
        }

        try
        {
            await using var db = await contexts.CreateDbContextAsync(ct);
            db.CurrentUserId = Guid.Empty;
            var linkId = await db.AppleLinks.Where(l => l.Subject == subject).Select(l => (Guid?)l.Id).FirstOrDefaultAsync(ct);
            if (linkId is null)
            {
                return;
            }

            var text = protector.Protect(subject, refreshToken);
            var grant = await db.AppleGrants.FirstOrDefaultAsync(g => g.LinkId == linkId && g.ClientId == clientId, ct);
            if (grant is null)
            {
                grant = new AppleGrant { LinkId = linkId.Value, ClientId = clientId, Protected = text };
                db.AppleGrants.Add(grant);
            }

            grant.Protected = text;
            grant.CreatedAt = (clock ?? TimeProvider.System).GetUtcNow();
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A parallel sign-in of the same Apple ID saved first, or the database is away. The next sign-in brings another.
            logger.LogWarning("An Apple token was not kept: {Reason}", ex.GetType().Name);
        }
    }

    /// <summary>
    /// True when the account has an Apple ID that this server cannot withdraw at Apple, so the person has to do it there:
    /// it was linked before tokens were kept, or in the app, whose token the website's sign-in does not bring.
    /// </summary>
    public async Task<bool> IsLeftToThePersonAsync(Guid userId, CancellationToken ct = default)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = Guid.Empty;
        var link = await db.AppleLinks.AsNoTracking().FirstOrDefaultAsync(l => l.UserId == userId, ct);
        if (link is null)
        {
            return false;
        }

        var clients = await db.AppleGrants.Where(g => g.LinkId == link.Id).Select(g => g.ClientId).ToListAsync(ct);
        return link.LinkedOnWeb ? clients.Count == 0 : !clients.Intersect(apps.AllowedAudiences, StringComparer.Ordinal).Any();
    }
}
