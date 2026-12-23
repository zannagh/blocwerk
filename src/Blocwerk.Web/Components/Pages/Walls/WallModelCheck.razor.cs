// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Components.Shared.ModelCheck;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// The page on which an admin of a wall confirms or drops the first 3D model a scan made of it. It runs on the server and
/// calls the service itself, so there is no address of its own to send a decision to. A decision names the model on the
/// page; after a refusal the page looks again and says what is known by then, and nothing about who was faster.
/// </summary>
public partial class WallModelCheck : IAsyncDisposable
{
    private ScanModelCheck? check;
    private ModelCheckAnswers? answers;
    private IJSObjectReference? module;
    private string? closed;
    private string? notice;
    private string? now;
    private bool missing;
    private bool busy;
    private bool restored;
    private bool refused;

    [Parameter]
    public Guid WallId { get; set; }

    [Parameter]
    public Guid ScanId { get; set; }

    [Inject]
    private IWallScanProcessService Processing { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private ILogger<WallModelCheck> Logger { get; set; } = default!;

    private IReadOnlyList<ScanAskReason> Doubts => check?.Doubts ?? [];

    /// <summary>The page's address.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="scanId">The scan whose model waits.</param>
    /// <returns>A path from the site's root.</returns>
    public static string Address(Guid wallId, Guid scanId) => $"/walls/{wallId}/scans/{scanId}/model";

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

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (refused)
        {
            refused = false;
            await CallAsync<object?>("showNotice");
        }

        // The answers from before a reload, once there is something to answer; the buttons wait for them.
        if (restored || answers is null)
        {
            return;
        }

        var kept = await CallAsync<string?>("read", Address(WallId, ScanId));
        if (!restored)
        {
            restored = true;
            answers.Read(kept);
            StateHasChanged();
        }
    }

    private async Task LoadAsync()
    {
        try
        {
            check = await Processing.GetModelCheckAsync(WallId, ScanId, CancellationToken.None);
        }
        catch (UnauthorizedAccessException)
        {
            closed = ModelCheckWords.AdminsOnly;
        }
        catch (KioskRestrictedException)
        {
            closed = "A 3D model is checked on your own device, not on this wall tablet.";
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not read the proposed 3D model of scan {ScanId} on wall {WallId}", ScanId, WallId);
            closed = "The 3D model could not be loaded. Reload the page and try again.";
        }

        if (check?.Proposal is { } proposal && answers?.ModelId != proposal.ModelId)
        {
            (answers, now) = (new ModelCheckAnswers(proposal, Doubts.Contains(ScanAskReason.Angle), check.WallAngle), null);
        }
    }

    private Task KeepAsync() => CallAsync<object?>("write", Address(WallId, ScanId), answers?.Write()).AsTask();

    private async Task ShowPieceAsync(string id)
    {
        now = id;
        var index = check?.Proposal?.Unsure.ToList().FindIndex(p => p.Id == id) ?? -1;
        await CallAsync<object?>("showPiece", ModelCheckPieces.Anchor(index));
    }

    private async Task ConfirmAsync()
    {
        if (answers is not { } given)
        {
            return;
        }

        if (given.Open is [var first, ..])
        {
            missing = true;
            await ShowPieceAsync(first.Id);
            return;
        }

        if (given.AngleOpen)
        {
            missing = true;
            await CallAsync<object?>("showPiece", ModelCheckAngle.Anchor);
            return;
        }

        // Closing the page does not stop it: the model would be active and nothing would go on.
        await DecideAsync(() => Processing.ConfirmProposalAsync(WallId, ScanId, given.ToConfirmation(), CancellationToken.None));
    }

    private Task DropAsync() => DecideAsync(() => Processing.DiscardProposalAsync(WallId, ScanId, answers?.ModelId, CancellationToken.None));

    private async Task DecideAsync(Func<Task> decide)
    {
        if (busy)
        {
            return;
        }

        (busy, notice) = (true, null);
        var decided = answers?.ModelId;
        try
        {
            await decide();
        }
        catch (Exception ex)
        {
            var refusal = ActionErrorText.Sentence(ex, Logger, "That did not work. Try again.", WallId);
            await LoadAsync();
            var another = check?.Proposal is { } proposal && proposal.ModelId != decided;
            notice = another ? ModelCheckWords.NewModel : check?.State == ScanModelCheckState.Waits ? refusal : null;
            (missing, busy, refused) = (false, false, true);
            return;
        }

        // The wall's page says what happens now; Back from there does not lead here again.
        Navigation.NavigateTo($"/walls/{WallId}", replace: true);
    }

    /// <summary>Calls the page's script; without it only the comfort is missing.</summary>
    private async ValueTask<T?> CallAsync<T>(string name, params object?[] args)
    {
        try
        {
            module ??= await JS.InvokeAsync<IJSObjectReference>("import", "/js/model-check.js");
            return await module.InvokeAsync<T>(name, args);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException)
        {
            return default;
        }
    }
}
