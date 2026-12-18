// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Web.Endpoints.Feed;

namespace Blocwerk.Web.Access;

/// <summary>
/// How many circuits callers with nothing (nobody signed in, no kiosk tablet, no visit link) may hold open: at most
/// <see cref="PerAddress"/> from one address (an IPv6 caller per /64) and <see cref="Total"/> in all, so a flood of
/// anonymous circuits (on the share pages, the only pages that still give a signed-out caller one) cannot crowd out the
/// members' circuits or the retained ones they resume. Visitors of a public wall get static pages and no circuit at all.
/// </summary>
/// <param name="perAddress">The most circuits one address may hold.</param>
/// <param name="total">The most anonymous circuits in all.</param>
public sealed class AnonymousCircuitCaps(int perAddress = AnonymousCircuitCaps.PerAddress, int total = AnonymousCircuitCaps.Total)
{
    /// <summary>The default per address.</summary>
    public const int PerAddress = 10;

    /// <summary>The default in all.</summary>
    public const int Total = 300;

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

    /// <summary>Counts <paramref name="connectionId"/> in, unless its address or the instance is at its cap.</summary>
    /// <param name="connectionId">The connection.</param>
    /// <param name="address">Its client address.</param>
    /// <returns>False when a cap is reached: the connection is refused.</returns>
    public bool TryEnter(string connectionId, IPAddress? address)
    {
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
}
