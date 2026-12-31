// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.OwnRunners;
using Blocwerk.Core.Recognition.Remote;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>A guard round a server service must offer everything the service offers: callers ask for more by type.</summary>
public class OwnRunnersOnlyGuardShapeTests
{
    [Fact]
    public void TheMatchersGuard_PassesTheCarryPassOn_ForAWallWithoutTheSwitch()
    {
        using var h = new WallTestHarness();
        var inner = Substitute.For<IHoldOverlapMatcher, IHoldCarryMatcher>();
        object guard = new GuardedHoldOverlapMatcher(inner, new OwnRunnersOnlyGate(h.RootContextFactory));

        var carry = Assert.IsAssignableFrom<IHoldCarryMatcher>(guard);
        using var wall = RecognitionWallScope.Begin(h.WallId);
        carry.MatchCarry([], [], [], [], HoldOverlapDirection.Right);

        ((IHoldCarryMatcher)inner).Received(1).MatchCarry([], [], [], [], HoldOverlapDirection.Right);
        inner.DidNotReceiveWithAnyArgs().Match(default!, default!, default!, default!, default);
    }

    [Fact]
    public void EveryGuard_OffersEverythingTheServersOwnServiceOffers()
    {
        var servers = typeof(IHoldOverlapMatcher).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.Name.StartsWith("Gated", StringComparison.Ordinal)).ToList();
        var missing = new List<string>();
        foreach (var guard in typeof(OwnRunnersOnlyGate).Assembly.GetTypes().Where(t => t.Namespace == typeof(OwnRunnersOnlyGate).Namespace
                     && t.Name.StartsWith("Guarded", StringComparison.Ordinal)))
        {
            var guarded = guard.GetInterfaces();
            missing.AddRange(
                from server in servers
                where server.GetInterfaces().Any(guarded.Contains)
                from offered in server.GetInterfaces()
                where offered != typeof(IDisposable) && !guarded.Contains(offered)
                select $"{guard.Name} hides {offered.Name}");

            // A default member of the interface, left to the interface, would skip the service's own.
            missing.AddRange(
                from face in guarded
                from member in guard.GetInterfaceMap(face).TargetMethods
                where member.DeclaringType != guard
                select $"{guard.Name} leaves {face.Name}.{member.Name} to the interface");
        }

        Assert.Empty(missing);
    }
}
