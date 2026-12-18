// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Threading.RateLimiting;
using Blocwerk.Web.Endpoints.Feed;

namespace Blocwerk.Web.Access;

/// <summary>
/// The limits on circuits of callers with nothing, while the instance runs public walls (<see cref="AnonymousCircuitCapFilter"/>):
/// <list type="bullet">
/// <item><description>Every circuit such a caller starts or resumes, on any page, takes from a start rate per address
/// (an IPv6 caller per /64): <see cref="StartBurst"/> at once, then one every <see cref="StartEvery"/>. A client can name
/// any page, or start on a help page and add components later, so the rate is not tied to the page.</description></item>
/// <item><description>Circuits started on a share page are also held live: at most <see cref="PerAddress"/> open from one
/// address and <see cref="Total"/> in all.</description></item>
/// </list>
/// Why the start rate: a circuit whose connection closes is kept to be resumed, and the instance keeps at most a fixed
/// number of those (the oldest go first). A caller who keeps opening and closing circuits would fill that store with
/// circuits nobody resumes and push out the ones members come back to; the start rate bounds how fast one address can
/// add to it. Visitors of a public wall get static pages and no circuit at all.
/// </summary>
/// <param name="perAddress">The most circuits one address may hold.</param>
/// <param name="total">The most anonymous circuits in all.</param>
public sealed class AnonymousCircuitCaps(int perAddress = AnonymousCircuitCaps.PerAddress, int total = AnonymousCircuitCaps.Total)
{
    /// <summary>The default per address.</summary>
    public const int PerAddress = 40;

    /// <summary>The default in all.</summary>
    public const int Total = 300;

    /// <summary>Starts one address may make at once.</summary>
    public const int StartBurst = 40;

    /// <summary>How often one address gets one more start after that.</summary>
    public static readonly TimeSpan StartEvery = TimeSpan.FromSeconds(10);

    private readonly PartitionedRateLimiter<string> starts = PartitionedRateLimiter.Create<string, string>(
        address => RateLimitPartition.GetTokenBucketLimiter(
            address,
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = StartBurst,
                TokensPerPeriod = 1,
                ReplenishmentPeriod = StartEvery,
                QueueLimit = 0,
                AutoReplenishment = true,
            }));

    private readonly object gate = new();
    private readonly Dictionary<string, int> byAddress = [];
    private readonly Dictionary<string, string> byConnection = [];
    private int open;

    /// <summary>Gets how many anonymous circuits are open.</summary>
    public int Open
    {
        get
        {
            lock (gate)
            {
                return open;
            }
        }
    }

    /// <summary>Takes one start from <paramref name="address"/>'s start rate; false when it is used up.</summary>
    /// <param name="address">The client address.</param>
    /// <returns>Whether the circuit may start or resume.</returns>
    public bool TryStart(IPAddress? address) => TakeStart(FeedAddress.PartitionOf(address));

    /// <summary>Counts <paramref name="connectionId"/> in as a live share-page circuit, unless its address or the instance is at its cap.</summary>
    /// <param name="connectionId">The connection.</param>
    /// <param name="address">Its client address.</param>
    /// <returns>False when a cap is reached: the connection is refused.</returns>
    public bool TryEnter(string connectionId, IPAddress? address) => TryEnter(connectionId, address, out _);

    /// <summary>
    /// As <see cref="TryEnter(string, IPAddress?)"/>, and tells whether this call took the place: false for a connection
    /// that was counted already, whose place a refusal later in the same call must not give back.
    /// </summary>
    /// <param name="connectionId">The connection.</param>
    /// <param name="address">Its client address.</param>
    /// <param name="newlyEntered">True when this call counted the connection in.</param>
    /// <returns>False when a cap is reached: the connection is refused.</returns>
    public bool TryEnter(string connectionId, IPAddress? address, out bool newlyEntered)
    {
        newlyEntered = false;
        var partition = FeedAddress.PartitionOf(address);
        lock (gate)
        {
            if (byConnection.ContainsKey(connectionId))
            {
                return true;
            }

            var held = byAddress.GetValueOrDefault(partition);
            if (held >= perAddress || open >= total)
            {
                return false;
            }

            byAddress[partition] = held + 1;
            byConnection[connectionId] = partition;
            open++;
            newlyEntered = true;
            return true;
        }
    }

    /// <summary>Counts <paramref name="connectionId"/> out, if it was counted in.</summary>
    /// <param name="connectionId">The connection.</param>
    public void Leave(string connectionId)
    {
        lock (gate)
        {
            if (!byConnection.Remove(connectionId, out var partition))
            {
                return;
            }

            open--;
            if (--byAddress[partition] == 0)
            {
                byAddress.Remove(partition);
            }
        }
    }

    private bool TakeStart(string partition)
    {
        using var lease = starts.AttemptAcquire(partition);
        return lease.IsAcquired;
    }
}
