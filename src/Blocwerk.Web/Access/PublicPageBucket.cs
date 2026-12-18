// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Endpoints;

namespace Blocwerk.Web.Access;

/// <summary>
/// The per-address bucket of the static pages for a visitor of a public wall, its own and smaller than the wall's
/// anonymous reads: a boulder page issues a visit and reads every person of the wall, so <see cref="Burst"/> loads at once
/// and then <see cref="PerMinute"/> a minute.
/// </summary>
/// <param name="burst">The bucket's size.</param>
/// <param name="period">How often one load is refilled; a test may stop the refill.</param>
public sealed class PublicPageBucket(int burst = PublicPageBucket.Burst, TimeSpan? period = null) : IDisposable
{
    /// <summary>Loads one address may make at once.</summary>
    public const int Burst = 120;

    /// <summary>Loads one address gets back per minute after that.</summary>
    public const int PerMinute = 120;

    /// <summary>
    /// The <c>Retry-After</c> of a refused load, in whole seconds: when the next load comes back (at least one second, the
    /// header's smallest step).
    /// </summary>
    public static readonly int RetryAfterSeconds = Math.Max(1, (int)Math.Ceiling(60.0 / PerMinute));

    private readonly AnonymousReadRateLimiter limiter =
        new(burst, 1, period ?? TimeSpan.FromMinutes(1.0 / PerMinute));

    /// <summary>Takes one load from <paramref name="address"/>'s bucket; false when it is empty.</summary>
    /// <param name="address">The client address.</param>
    /// <returns>Whether the load may go on.</returns>
    public bool TryAcquire(System.Net.IPAddress? address) => limiter.TryAcquire(address);

    /// <inheritdoc />
    public void Dispose() => limiter.Dispose();
}
