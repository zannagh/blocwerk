// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Core.Tests.EditorCopies;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>A renderer for the product components, with stand-ins for their services.</summary>
internal sealed class ProductPages
{
    private LivePageRenderer? renderer;

    public IHoldProductService Products { get; } = Substitute.For<IHoldProductService>();

    public IWallHoldProductService Walls { get; } = Substitute.For<IWallHoldProductService>();

    public IHoldProductAdminService Admin { get; } = Substitute.For<IHoldProductAdminService>();

    public RecordingActivator Components { get; } = new();

    public IKioskContext Kiosk { get; } = Substitute.For<IKioskContext>();

    public async Task<LivePageRenderer> OpenAsync<T>(Dictionary<string, object?> parameters)
        where T : IComponent
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddAuthorizationCore(o => o.AddPolicy(BlocwerkPolicies.AppAdmin, p => p.RequireAssertion(_ => false)))
            .AddCascadingValue(_ => Task.FromResult(new AuthenticationState(new ClaimsPrincipal())))
            .AddSingleton(Products)
            .AddSingleton(Walls)
            .AddSingleton(Admin)
            .AddSingleton(Kiosk)
            .AddSingleton(Substitute.For<IJSRuntime>())
            .AddSingleton<IComponentActivator>(Components)
            .AddSingleton<NavigationManager, StillNavigation>()
            .BuildServiceProvider();
        renderer = new LivePageRenderer(services) { CanFocus = true };
        await renderer.OpenAsync<T>(ParameterView.FromDictionary(parameters));
        return renderer;
    }

    public async Task PressAsync(string button)
    {
        var page = await renderer!.ReadAsync();
        await renderer.FireAsync(page.Button(button) ?? throw new InvalidOperationException($"No '{button}' in {page.Html}"), "click", new MouseEventArgs());
    }

    /// <summary>Types into the field that shows <paramref name="value"/>.</summary>
    public async Task TypeAsync(string value, string typed)
    {
        var page = await renderer!.ReadAsync();
        var bound = page.Find("input", e => e["value"] == value) is not null ? "input" : "change";
        var field = page.Find(bound, e => e["value"] == value) ?? throw new InvalidOperationException($"No field with '{value}' in {page.Html}");
        await renderer.FireAsync(field, bound, new ChangeEventArgs { Value = typed });
    }
}
