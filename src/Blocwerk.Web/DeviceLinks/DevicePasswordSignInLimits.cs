// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Threading.RateLimiting;

namespace Blocwerk.Web.DeviceLinks;

/// <summary>
/// The password sign-in's limit per login name, which a rate-limit policy cannot give (the policy runs before the body
/// is read). Counts every attempt for a name, existing or not, so a name's answers look alike.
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
    /// Takes one attempt from the budget of <paramref name="login"/> (trimmed, case ignored). False when it is spent,
    /// with the time until the window ends.
    /// </summary>
    public bool TryAttempt(string login, out TimeSpan retryAfter)
    {
        using var lease = perLogin.AttemptAcquire(login.Trim().ToLowerInvariant());
        retryAfter = lease.TryGetMetadata(MetadataName.RetryAfter, out var after) ? after : Window;
        return lease.IsAcquired;
    }

    public void Dispose()
    {
        perLogin.Dispose();
    }
}
