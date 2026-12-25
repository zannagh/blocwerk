// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Threading.RateLimiting;
using Blocwerk.Web.Endpoints;

namespace Blocwerk.Web.Access;

/// <summary>
/// The buckets for mailing codes to new addresses: one per network address (an IPv6 caller per /64), and one over all for
/// sign-ups alone. A climbing gym is one network address, and a course may sign up together, so it gets
/// <see cref="PerNetwork"/> codes at once and one more every two minutes. Over all it is <see cref="Total"/> at once and
/// one more every twelve seconds.
/// </summary>
/// <param name="burst">The size of an address's bucket.</param>
/// <param name="period">How often an address gets one back; a test may stop the refill.</param>
/// <param name="total">The size of the bucket over all.</param>
/// <param name="totalPeriod">How often that one gets one back.</param>
public sealed class SignupCodeBuckets(
    int burst = SignupCodeBuckets.PerNetwork,
    TimeSpan? period = null,
    int total = SignupCodeBuckets.Total,
    TimeSpan? totalPeriod = null) : IDisposable
{
    /// <summary>The codes one address may have mailed at once.</summary>
    public const int PerNetwork = 30;

    /// <summary>The codes all addresses together may have mailed at once.</summary>
    public const int Total = 300;

    private readonly AnonymousReadRateLimiter networks = new(burst, 1, period ?? TimeSpan.FromMinutes(2));

    private readonly TokenBucketRateLimiter all = new(new TokenBucketRateLimiterOptions
    {
        TokenLimit = total,
        TokensPerPeriod = 1,
        ReplenishmentPeriod = totalPeriod ?? TimeSpan.FromSeconds(12),
        QueueLimit = 0,
        AutoReplenishment = true,
    });

    /// <summary>Takes one from <paramref name="address"/>'s bucket; false when it is empty.</summary>
    /// <param name="address">The client address.</param>
    /// <returns>Whether this address has one left.</returns>
    public bool TryTakeForNetwork(IPAddress? address) => networks.TryAcquire(address);

    /// <summary>Takes one from the bucket over all; false when it is empty.</summary>
    /// <returns>Whether one is left.</returns>
    public bool TryTakeOfAll()
    {
        using var lease = all.AttemptAcquire();
        return lease.IsAcquired;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        networks.Dispose();
        all.Dispose();
    }
}
