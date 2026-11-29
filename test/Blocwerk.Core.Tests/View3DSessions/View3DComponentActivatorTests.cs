// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Components.Pages.Walls;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.State;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.View3DSessions;

/// <summary>
/// The circuit side of a 3D view session: starting any page other than the 3D page as a root component fails, the 3D
/// page and plain components (its children, the layout's islands) are made as usual, and nothing changes for any other
/// session.
/// </summary>
public sealed class View3DComponentActivatorTests
{
    [Theory]
    [InlineData(typeof(WallDetail))]
    [InlineData(typeof(BoulderDetail))]
    public void A3DSession_CannotStartAnotherPage(Type page)
    {
        var activator = Activator(WallVisitScope.View3D);

        Assert.True(activator.IsRefused(page));
        Assert.Throws<InvalidOperationException>(() => activator.CreateInstance(page));
    }

    [Fact]
    public void A3DSession_GetsThe3DPageAndPlainComponents()
    {
        var activator = Activator(WallVisitScope.View3D);

        Assert.IsType<Wall3D>(activator.CreateInstance(typeof(Wall3D)));
        Assert.False(activator.IsRefused(typeof(Wall3DStage)));
    }

    [Fact]
    public void AVisitorOrAMember_CanStartAnyPage()
    {
        Assert.False(Activator(WallVisitScope.Wall).IsRefused(typeof(WallDetail)));
        Assert.False(Activator(null).IsRefused(typeof(WallDetail)));
    }

    private static View3DComponentActivator Activator(WallVisitScope? scope)
    {
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(false);
        kiosk.VisitorWallId.Returns(scope is null ? null : Guid.NewGuid());
        kiosk.VisitorScope.Returns(scope ?? WallVisitScope.Wall);
        return new View3DComponentActivator(new ServiceCollection().BuildServiceProvider(), kiosk);
    }
}
