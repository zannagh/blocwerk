// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>A page address that stays where it is, for a component that only listens for leaving.</summary>
internal sealed class StillNavigation : NavigationManager, INavigationInterception
{
    public StillNavigation() => Initialize("https://wall.test/", "https://wall.test/");

    public Task EnableNavigationInterceptionAsync() => Task.CompletedTask;

    protected override void SetNavigationLockState(bool value)
    {
    }

    protected override void NavigateToCore(string uri, NavigationOptions options)
    {
    }
}
