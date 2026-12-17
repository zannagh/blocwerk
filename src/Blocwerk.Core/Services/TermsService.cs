// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <inheritdoc />
public sealed class TermsService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    IKioskContext? kioskContext = null) : ITermsService
{
    /// <inheritdoc />
    public async Task AcceptAsync(CancellationToken ct = default)
    {
        KioskGuard.EnsureNotKiosk(kioskContext, "Agreeing to the community rules");
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await contexts.CreateDbContextAsync(ct);
        var now = DateTimeOffset.UtcNow;
        await db.Users
            .Where(u => u.Id == user.Id && u.TermsAcceptedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.TermsAcceptedAt, now), ct);
        currentUser.InvalidateCache();
    }
}
