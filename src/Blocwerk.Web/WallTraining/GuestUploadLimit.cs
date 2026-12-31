// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Threading.RateLimiting;
using Blocwerk.Authentication.Endpoints;

namespace Blocwerk.Web.WallTraining;

/// <summary>
/// Uploads of visitors without an account, per client address (an IPv6 address counts as its /64): one at a time and
/// <see cref="PerHour"/> an hour. Held in memory only; the limiter drops an address once its hour is over and idle.
/// </summary>
public sealed class GuestUploadLimit : IDisposable
{
    public const int PerHour = 10;

    /// <summary>Visitors' uploads received at the same moment, all together: each is written to disk as it arrives.</summary>
    public const int AtOnceAll = 4;

    private readonly PartitionedRateLimiter<string> atOnce = PartitionedRateLimiter.Create<string, string>(
        address => RateLimitPartition.GetConcurrencyLimiter(address, _ => new ConcurrencyLimiterOptions { PermitLimit = 1, QueueLimit = 0 }));

    private readonly PartitionedRateLimiter<string> everybody = PartitionedRateLimiter.Create<string, string>(
        _ => RateLimitPartition.GetConcurrencyLimiter(
            string.Empty, _ => new ConcurrencyLimiterOptions { PermitLimit = AtOnceAll, QueueLimit = 0 }));

    private readonly PartitionedRateLimiter<string> hourly = PartitionedRateLimiter.Create<string, string>(
        address => RateLimitPartition.GetFixedWindowLimiter(
            address,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = PerHour, Window = TimeSpan.FromHours(1), QueueLimit = 0 }));

    private readonly PartitionedRateLimiter<string> both;

    public GuestUploadLimit() => both = PartitionedRateLimiter.CreateChained(atOnce, everybody, hourly);

    /// <summary>A permit to upload, held until it ends; null when there is none.</summary>
    public IDisposable? TryEnter(IPAddress? address)
    {
        var lease = both.AttemptAcquire(FeedAddress.PartitionOf(address));
        if (lease.IsAcquired)
        {
            return lease;
        }

        lease.Dispose();
        return null;
    }

    public void Dispose()
    {
        both.Dispose();
        atOnce.Dispose();
        everybody.Dispose();
        hourly.Dispose();
    }
}
