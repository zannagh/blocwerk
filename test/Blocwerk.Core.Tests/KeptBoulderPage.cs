// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Pages.Walls;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blocwerk.Core.Tests;

/// <summary>One boulder page that is kept while its address changes to another boulder.</summary>
internal sealed class KeptBoulderPage : ComponentBase
{
    private Guid? shown;

    [Parameter]
    public Guid WallId { get; set; }

    [Parameter]
    public Guid BoulderId { get; set; }

    [Parameter]
    public Action<KeptBoulderPage>? Made { get; set; }

    public void GoTo(Guid boulderId)
    {
        shown = boulderId;
        StateHasChanged();
    }

    protected override void OnInitialized() => Made?.Invoke(this);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenComponent<BoulderDetail>(0);
        builder.AddComponentParameter(1, nameof(BoulderDetail.WallId), WallId);
        builder.AddComponentParameter(2, nameof(BoulderDetail.BoulderId), shown ?? BoulderId);
        builder.CloseComponent();
    }
}
