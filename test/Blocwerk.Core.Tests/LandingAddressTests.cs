// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Pages.Landing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Core.Tests;

/// <summary>"/landing" is the landing page's own address, open to anybody.</summary>
public sealed class LandingAddressTests
{
    [Fact]
    public void LandingHome_HasAnAddressOfItsOwn_OpenToAnybody()
    {
        var routes = typeof(LandingHome).GetCustomAttributes(typeof(RouteAttribute), false).Cast<RouteAttribute>();

        Assert.Equal("/landing", Assert.Single(routes).Template);
        Assert.Single(typeof(LandingHome).GetCustomAttributes(typeof(AllowAnonymousAttribute), false));
    }
}
