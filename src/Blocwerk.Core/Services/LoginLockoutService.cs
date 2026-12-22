using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Services;

/// <summary>
/// <see cref="ILoginLockoutService"/> over the EF store. Each call owns its own short-lived DbContext so
/// the lockout state is always read/written against the authoritative row, independent of any cached or
/// AsNoTracking user the caller may be holding.
/// </summary>
public class LoginLockoutService : ILoginLockoutService
{
    // Policy: lock after this many consecutive failures, for this long. Small enough to stop an online
    // brute force of a 6-digit code (or a password) while staying a mild nuisance for a fat-fingering user.
    private const int MaxFailures = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private readonly IDbContextFactory<BlocwerkDbContext> dbContextFactory;
    private readonly ILogger logger;

    public LoginLockoutService(IDbContextFactory<BlocwerkDbContext> dbContextFactory, ILogger<LoginLockoutService>? logger = null)
    {
        this.dbContextFactory = dbContextFactory;
        this.logger = logger ?? NullLogger<LoginLockoutService>.Instance;
    }

    public async Task<bool> TryCountAsync(Guid userId)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync();
        var now = DateTimeOffset.UtcNow;
        DateTimeOffset? until = now.Add(LockoutDuration);

        // One statement counts and decides. A lockout that has passed starts the count again.
        var counted = await dbContext.Users
            .Where(u => u.Id == userId && (u.LockoutUntil == null || u.LockoutUntil <= now))
            .ExecuteUpdateAsync(s => s
                .SetProperty(u => u.LockoutUntil, u => (u.LockoutUntil == null ? u.FailedAuthCount : 0) + 1 >= MaxFailures ? until : null)
                .SetProperty(u => u.FailedAuthCount, u => (u.LockoutUntil == null ? u.FailedAuthCount : 0) + 1)) == 1;
        if (!counted && userId != Guid.Empty)
        {
            LimitNotice.Reached(logger, "sign-in");
        }

        return counted;
    }

    public async Task GiveBackAsync(Guid userId)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync();
        await dbContext.Users
            .Where(u => u.Id == userId && u.FailedAuthCount > 0)
            .ExecuteUpdateAsync(s => s
                .SetProperty(u => u.LockoutUntil, u => u.FailedAuthCount - 1 >= MaxFailures ? u.LockoutUntil : null)
                .SetProperty(u => u.FailedAuthCount, u => u.FailedAuthCount - 1));
    }

    public async Task ResetAsync(Guid userId)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync();
        var user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
        {
            return;
        }

        if (user.FailedAuthCount == 0 && user.LockoutUntil is null)
        {
            return;
        }

        user.FailedAuthCount = 0;
        user.LockoutUntil = null;
        await dbContext.SaveChangesAsync();
    }
}
