// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.ScanView;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The scan imagery behind the picker's panel photo, as the viewer shows it (<see cref="ScanZoomSources"/>).</summary>
public partial class HoldPicker
{
    private ScanZoomSources scan = ScanZoomSources.None;

    [Inject]
    private IScanViewService ScanViews { get; set; } = null!;

    [Inject]
    private ILogger<HoldPicker> Logger { get; set; } = null!;

    protected override async Task OnInitializedAsync() => scan = await ScanZoomSources.LoadAsync(ScanViews, WallId, Logger);
}
