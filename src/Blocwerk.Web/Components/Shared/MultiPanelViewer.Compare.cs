// <copyright file="MultiPanelViewer.Compare.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The comparison slider: the other state's photo of the shown panel, under a line the user drags.</summary>
public partial class MultiPanelViewer
{
    /// <summary>The state to compare with; null (the default) shows no slider.</summary>
    [Parameter]
    public PanelCompare? Compare { get; set; }

    // The other state's panel at the shown place, or null when there is nothing to compare there.
    private WallPanelInfo? ComparePanel => _panel is null ? null : Compare?.PanelAt(_panel.Col, _panel.Row);

    // Names this viewer to panel-compare.js: its element is already gone from the page when it is disposed.
    private readonly string compareKey = Guid.NewGuid().ToString("N");

    private bool comparing;

    private async Task SyncCompareAsync()
    {
        if (Compare is null)
        {
            // The boulder was reviewed while the page is open: there is no line any more.
            await DisposeCompareAsync();
        }
        else
        {
            comparing = true;
            await JS.InvokeVoidAsync("bwPanelCompare.sync", _viewportRef, compareKey);
        }
    }

    private async Task DisposeCompareAsync()
    {
        if (!comparing)
        {
            return;
        }

        comparing = false;
        try
        {
            await JS.InvokeVoidAsync("bwPanelCompare.dispose", compareKey);
        }
        catch (Exception)
        {
            // The circuit is usually already gone on dispose; the page and its observers go with it.
        }
    }
}
