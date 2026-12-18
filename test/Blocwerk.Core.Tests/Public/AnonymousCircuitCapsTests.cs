// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Web.Access;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// Callers with nothing hold a bounded number of circuits: a few per address (an IPv6 caller per /64) and a bounded
/// number in all; a connection that leaves frees its place, and one counted twice is counted once.
/// </summary>
public sealed class AnonymousCircuitCapsTests
{
    private static readonly IPAddress Gym = IPAddress.Parse("203.0.113.7");

    [Fact]
    public void OneAddress_HoldsAtMostItsShare_AndALeavingConnectionFreesItsPlace()
    {
        var caps = new AnonymousCircuitCaps(perAddress: 2, total: 10);

        Assert.True(caps.TryEnter("a", Gym));
        Assert.True(caps.TryEnter("b", Gym));
        Assert.False(caps.TryEnter("c", Gym));
        Assert.True(caps.TryEnter("d", IPAddress.Parse("198.51.100.1")));

        caps.Leave("a");

        Assert.True(caps.TryEnter("c", Gym));
        Assert.Equal(3, caps.Open);
    }

    [Fact]
    public void AllAddresses_HoldAtMostTheTotal()
    {
        var caps = new AnonymousCircuitCaps(perAddress: 5, total: 3);

        for (var i = 0; i < 3; i++)
        {
            Assert.True(caps.TryEnter($"c{i}", IPAddress.Parse($"198.51.100.{i + 1}")));
        }

        Assert.False(caps.TryEnter("late", IPAddress.Parse("198.51.100.99")));
    }

    [Fact]
    public void ACallerOfOneIPv6Network_IsOneAddress_AndACountedConnectionIsCountedOnce()
    {
        var caps = new AnonymousCircuitCaps(perAddress: 1, total: 10);

        Assert.True(caps.TryEnter("a", IPAddress.Parse("2001:db8:1:2::1")));
        Assert.True(caps.TryEnter("a", IPAddress.Parse("2001:db8:1:2::1")));
        Assert.False(caps.TryEnter("b", IPAddress.Parse("2001:db8:1:2::ffff")));
        caps.Leave("missing");

        Assert.Equal(1, caps.Open);
    }

    [Fact]
    public void OpeningAndClosingCircuits_RunsIntoTheStartRate_SoRetainedOnesCannotPileUp()
    {
        var caps = new AnonymousCircuitCaps(perAddress: 100, total: 1000);
        var started = 0;
        for (var i = 0; i < AnonymousCircuitCaps.StartBurst + 5; i++)
        {
            if (caps.TryEnter($"c{i}", Gym))
            {
                started++;
                caps.Leave($"c{i}");
            }
        }

        Assert.Equal(AnonymousCircuitCaps.StartBurst, started);
        Assert.True(caps.TryEnter("elsewhere", IPAddress.Parse("198.51.100.2")));
    }

    [Fact]
    public void TheDefaults_LeaveRoomForAGymsTablets_AndBoundAFlood()
    {
        Assert.Equal(10, AnonymousCircuitCaps.PerAddress);
        Assert.Equal(300, AnonymousCircuitCaps.Total);
        Assert.Equal(TimeSpan.FromSeconds(30), AnonymousCircuitCaps.StartEvery);
    }
}
