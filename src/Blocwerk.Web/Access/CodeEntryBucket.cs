// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Endpoints;

namespace Blocwerk.Web.Access;

/// <summary>
/// The per-address bucket for entering a mailed code on the reset page: <see cref="PerMinute"/> at once and as many again
/// each minute. A climbing hall is one address, so it leaves room for a few people; the tries per code are counted apart.
/// </summary>
/// <param name="burst">The bucket's size.</param>
/// <param name="period">How often one entry is refilled; a test may stop the refill.</param>
public sealed class CodeEntryBucket(int burst = CodeEntryBucket.PerMinute, TimeSpan? period = null) : IDisposable
{
    /// <summary>Entries one address may make at once, and gets back per minute.</summary>
    public const int PerMinute = 10;

    private readonly AnonymousReadRateLimiter limiter = new(burst, 1, period ?? TimeSpan.FromMinutes(1.0 / PerMinute));

    /// <summary>Takes one entry from <paramref name="address"/>'s bucket; false when it is empty.</summary>
    /// <param name="address">The client address.</param>
    /// <returns>Whether the entry may be checked.</returns>
    public bool TryAcquire(System.Net.IPAddress? address) => limiter.TryAcquire(address);

    /// <inheritdoc />
    public void Dispose() => limiter.Dispose();
}
