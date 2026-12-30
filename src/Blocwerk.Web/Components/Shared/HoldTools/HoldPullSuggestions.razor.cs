// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Entities;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared.HoldTools;

/// <summary>The suggested pull directions on the wall editor's overlay, drawn in the browser.</summary>
public sealed partial class HoldPullSuggestions : IAsyncDisposable
{
    private ElementReference root;
    private IJSObjectReference? module;
    private IJSObjectReference? view;
    private bool gone;

    /// <summary>Gets or sets the holds with a suggestion, those on the overlay only.</summary>
    [Parameter]
    [EditorRequired]
    public IReadOnlyList<Hold> Suggested { get; set; } = [];

    /// <summary>Gets or sets the chosen hold, or null: its suggestion is drawn in full, whatever lies there.</summary>
    [Parameter]
    public Guid? ChosenId { get; set; }

    [Inject]
    private IJSRuntime Js { get; set; } = default!;

    [Inject]
    private ILogger<HoldPullSuggestions> Logger { get; set; } = default!;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        gone = true;
        await LetGoAsync();
    }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        try
        {
            module = await Js.InvokeAsync<IJSObjectReference>("import", "/js/wall-pull-suggestions.js");
            view = await module.InvokeAsync<IJSObjectReference>("attach", root);
            if (gone)
            {
                await LetGoAsync();
            }
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException)
        {
            // Without the arrows the editor works as before, and a chosen hold's row still offers its suggestion.
            Logger.LogWarning(ex, "The suggested pull directions are not drawn");
        }
    }

    private static string At(Hold hold) => string.Create(
        CultureInfo.InvariantCulture, $"{hold.X:0.#####} {hold.Y:0.#####} {hold.ProposedPullDx:0.#####} {hold.ProposedPullDy:0.#####}");

    private async Task LetGoAsync()
    {
        var (oldView, oldModule) = (view, module);
        (view, module) = (null, null);
        try
        {
            if (oldView is not null)
            {
                await oldView.InvokeVoidAsync("dispose");
                await oldView.DisposeAsync();
            }

            if (oldModule is not null)
            {
                await oldModule.DisposeAsync();
            }
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException)
        {
            // The browser is gone, and the arrows with it.
        }
    }
}
