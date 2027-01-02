// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture.Corrections;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Components.Shared.ModelCheck;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// The page on which an admin adds a piece the scan left out. An add names the model on the page; after a refusal the page
/// loads again and says why.
/// </summary>
public partial class WallMissingPieces : IAsyncDisposable
{
    private WallLeftOut? state;
    private IJSObjectReference? module;
    private string? closed;
    private string? refusal;
    private string? chosen;
    private string? added;
    private bool loaded;
    private bool busy;

    [Parameter]
    public Guid WallId { get; set; }

    [Inject]
    private IWallLeftOutService LeftOut { get; set; } = default!;

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private ILogger<WallMissingPieces> Logger { get; set; } = default!;

    private string? Warning => refusal ?? (state is { Block: not LeftOutBlock.None } s ? LeftOutWords.Sentence(s.Block) : null);

    private IReadOnlyList<ScanProposalFacet> Drawn => [.. state!.Pieces.Select(p => p.Facet)];

    private LeftOutPiece? Chosen => state?.Pieces.FirstOrDefault(p => p.Facet.Id == chosen);

    private IReadOnlyList<LeftOutPiece> Others => [.. state!.Pieces.Where(p => p.Facet.Id != chosen)];

    /// <summary>Null while nothing can be added, so the pieces have no buttons.</summary>
    private EventCallback<LeftOutPiece> Choose =>
        state is { Block: LeftOutBlock.None }
            ? EventCallback.Factory.Create<LeftOutPiece>(this, p => (chosen, added, refusal) = (p.Facet.Id, null, null))
            : default;

    /// <summary>The page's address.</summary>
    /// <param name="wallId">The wall.</param>
    /// <returns>A path from the site's root.</returns>
    public static string Address(Guid wallId) => $"/walls/{wallId}/pieces";

    public async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        try
        {
            if (module is not null)
            {
                await module.DisposeAsync();
            }
        }
        catch (Exception ex) when (ex is JSDisconnectedException or OperationCanceledException)
        {
            // The browser is gone, and the module with it.
        }
    }

    protected override Task OnParametersSetAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        try
        {
            state = await LeftOut.GetAsync(WallId);
        }
        catch (UnauthorizedAccessException)
        {
            closed = MissingPieceWords.AdminsOnly;
        }
        catch (KioskRestrictedException)
        {
            closed = "A surface is added on your own device, not on this wall tablet.";
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not read the left-out pieces of wall {WallId}", WallId);
            closed = "The 3D model could not be loaded. Reload the page and try again.";
        }

        loaded = true;
    }

    private int Number(ScanProposalFacet facet) => state!.Pieces.First(p => p.Facet.Id == facet.Id).Number;

    private async Task ShowPieceAsync(string id)
    {
        if (state?.Pieces.FirstOrDefault(p => p.Facet.Id == id) is not { } piece)
        {
            return;
        }

        try
        {
            module ??= await JS.InvokeAsync<IJSObjectReference>("import", "/js/model-check.js");
            await module.InvokeVoidAsync("showPiece", MissingPieceWords.Anchor(piece.Number));
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException)
        {
            // Without the script only the comfort is missing.
        }
    }

    private async Task AddAsync()
    {
        if (busy || state is null || chosen is not { } id)
        {
            return;
        }

        (busy, refusal) = (true, null);
        try
        {
            added = await LeftOut.AddAsync(WallId, id, state.ModelId);
        }
        catch (Exception ex)
        {
            refusal = ActionErrorText.Sentence(ex, Logger, "That did not work. Try again.", WallId);
        }

        chosen = null;
        await LoadAsync();

        // A block says it itself once the page is loaded again.
        if (state is { Block: not LeftOutBlock.None })
        {
            refusal = null;
        }

        busy = false;
    }
}
