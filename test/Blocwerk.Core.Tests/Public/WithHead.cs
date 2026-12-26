// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace Blocwerk.Core.Tests.Public;

/// <summary>A page with the head it fills, so a test reads its title and meta tags too.</summary>
internal sealed class WithHead<TPage> : ComponentBase
    where TPage : IComponent
{
    [Parameter]
    public Dictionary<string, object> Page { get; set; } = [];

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenComponent<HeadOutlet>(0);
        builder.CloseComponent();
        builder.OpenComponent<TPage>(1);
        builder.AddMultipleAttributes(2, Page);
        builder.CloseComponent();
    }
}
