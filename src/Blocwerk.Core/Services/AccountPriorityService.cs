// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Jobs.Priority;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary><see cref="IAccountPriorityService"/>: every call checks that the acting user is a site admin.</summary>
public sealed class AccountPriorityService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    ILogger<AccountPriorityService> logger,
    IKioskContext? kioskContext = null,
    IApiKeySessionContext? apiKeySession = null) : IAccountPriorityService
{
    private const string Action = "Changing job priorities";

    public async Task<AccountPriority?> GetAsync(Guid userId)
    {
        var (db, _) = await OpenForSiteAdminAsync();
        await using (db)
        {
            var account = await db.Users.IgnoreQueryFilters().AsNoTracking().Where(u => u.Id == userId && u.DeletedAt == null)
                .FirstOrDefaultAsync();
            return account is null ? null : new AccountPriority(account.Name, account.JobPriority, JobPriority.Effective(account.Role, null));
        }
    }

    public async Task SetAsync(Guid userId, int? priority)
    {
        ApiKeySessionGuard.EnsureNotApiKeySession(apiKeySession);
        if (priority is < JobPriority.Min or > JobPriority.Max)
        {
            throw new UserFacingException($"A priority is between {JobPriority.Min} and {JobPriority.Max}.");
        }

        var (db, adminId) = await OpenForSiteAdminAsync();
        await using (db)
        {
            var account = await db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Id == userId && u.DeletedAt == null)
                          ?? throw new UserFacingException("Account not found");
            account.JobPriority = priority;
            await db.SaveChangesAsync();
            logger.LogInformation("Job priority of {UserId} set to {Priority} by site admin {AdminId}", userId, priority, adminId);
        }
    }

    private async Task<(BlocwerkDbContext Db, Guid AdminId)> OpenForSiteAdminAsync()
    {
        var user = await currentUserService.GetCurrentUserAsync();
        var db = await dbContextFactory.CreateDbContextAsync();
        try
        {
            db.CurrentUserId = user.Id;
            KioskGuard.EnsureNotKiosk(kioskContext, db, Action);
            await AppAdminGuard.EnsureAppAdminAsync(db, user.Id, CancellationToken.None);
            return (db, user.Id);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }
}
