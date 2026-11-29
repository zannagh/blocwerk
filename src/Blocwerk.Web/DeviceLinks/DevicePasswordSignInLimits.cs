// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Threading.RateLimiting;

namespace Blocwerk.Web.DeviceLinks;

/// <summary>
/// The password sign-in's limit per account, which a rate-limit policy cannot give (the policy runs before the body is
/// read). An existing account is counted by its id, so its username and its e-mail share one budget; a login that names
/// no account is counted by its text (trimmed, case ignored).
/// </summary>
public sealed class DevicePasswordSignInLimits : IDisposable
{
    /// <summary>Attempts one login name may take per <see cref="Window"/>, successes included.</summary>
    public const int DefaultAttemptsPerLogin = 10;

    /// <summary>The window of the per-login limit, as long as the account lockout.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    private readonly PartitionedRateLimiter<string> perLogin;

    public DevicePasswordSignInLimits(int attemptsPerLogin = DefaultAttemptsPerLogin)
    {
        perLogin = PartitionedRateLimiter.Create<string, string>(
            login => RateLimitPartition.GetFixedWindowLimiter(login, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = attemptsPerLogin,
                Window = Window,
                QueueLimit = 0,
                AutoReplenishment = true,
            }));
    }

    /// <summary>
    /// Takes one attempt from the budget of the account <paramref name="accountId"/>, or, when the login names none, of
    /// <paramref name="login"/>. False when it is spent, with the time until the window ends.
    /// </summary>
    public bool TryAttempt(Guid? accountId, string login, out TimeSpan retryAfter)
    {
        var partition = accountId is { } id ? $"id:{id:N}" : $"login:{login.Trim().ToLowerInvariant()}";
        using var lease = perLogin.AttemptAcquire(partition);
        retryAfter = lease.TryGetMetadata(MetadataName.RetryAfter, out var after) ? after : Window;
        return lease.IsAcquired;
    }

    public void Dispose()
    {
        perLogin.Dispose();
    }
}
