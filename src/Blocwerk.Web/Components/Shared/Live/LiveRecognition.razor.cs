// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Recognition.Live;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared.Live;

/// <summary>
/// Watches the recognition of one photo (<see cref="RecognitionPreviews"/>) and hands the browser what is new, about once a
/// second. The page decides who may see it: it renders this only for somebody who may see the wall or the training photo.
/// It stays on the page after the end, until the page takes it away. Leaving the page stops only the watching.
/// </summary>
public partial class LiveRecognition : IAsyncDisposable
{
    /// <summary>Once everything is handed over: how often to ask whether the browser has shown it all.</summary>
    private static readonly TimeSpan EveryAtEnd = TimeSpan.FromMilliseconds(400);

    /// <summary>While the browser's tab is hidden: nothing is played there, so it hears only that the connection stands.</summary>
    private static readonly TimeSpan EveryHidden = TimeSpan.FromSeconds(5);

    /// <summary>A call the browser does not answer for this long is lost with its connection; what it held is sent again.</summary>
    private static readonly TimeSpan AnswerWithin = TimeSpan.FromSeconds(5);

    /// <summary>What a call gets on top for each hold it carries: a big wall over a slow line takes a while.</summary>
    private static readonly TimeSpan AnswerPerHold = TimeSpan.FromMilliseconds(20);

    private readonly CancellationTokenSource leaving = new();
    private ElementReference root;
    private IJSObjectReference? module;
    private IJSObjectReference? view;
    private string shownPhoto = string.Empty;
    private Guid? attempt;
    private int version;
    private int found;
    private bool visible;
    private bool waited;
    private bool stored;
    private bool ended;
    private bool hidden;

    /// <summary>Gets or sets how often it looks.</summary>
    internal static TimeSpan Every { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Gets or sets the wall or the training project.</summary>
    [Parameter]
    [EditorRequired]
    public Guid Subject { get; set; }

    /// <summary>Gets or sets the address of the photo.</summary>
    [Parameter]
    [EditorRequired]
    public string PhotoUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the viewer may edit the holds afterwards: only they see suggested
    /// directions, and the end then says what they can add.</summary>
    [Parameter]
    public bool CanEdit { get; set; }

    /// <summary>Gets or sets what stands here while there is nothing to watch.</summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>Gets or sets the buttons once holds were found.</summary>
    [Parameter]
    public RenderFragment? Found { get; set; }

    /// <summary>Gets or sets the buttons once the search ended without a hold.</summary>
    [Parameter]
    public RenderFragment? Nothing { get; set; }

    /// <summary>Gets or sets what hears whether the photo is shown here: true from the start on, false when the
    /// search failed or this view is taken off the page.</summary>
    [Parameter]
    public EventCallback<bool> OnShown { get; set; }

    [Inject]
    private RecognitionPreviews Previews { get; set; } = default!;

    [Inject]
    private IJSRuntime Js { get; set; } = default!;

    [Inject]
    private ILogger<LiveRecognition> Logger { get; set; } = default!;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        // Only cancelled, never disposed: the loop may still be reading it.
        await leaving.CancelAsync();
        if (visible)
        {
            // The page must not go on leaving out its own photo.
            visible = false;
            await OnShown.InvokeAsync(false);
        }

        await DropViewAsync();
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

        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    protected override void OnAfterRender(bool firstRender)
    {
        if (firstRender && RendererInfo.IsInteractive)
        {
            _ = WatchAsync(leaving.Token);
        }
    }

    private async Task WatchAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(Every);
        try
        {
            var goesOn = true;
            do
            {
                await InvokeAsync(async () => goesOn = await StepAsync(ct));
                timer.Period = hidden ? EveryHidden : stored ? EveryAtEnd : Every;
            }
            while (goesOn && await timer.WaitForNextTickAsync(ct));
        }
        catch (Exception ex) when (ex is OperationCanceledException or JSDisconnectedException or ObjectDisposedException)
        {
            // The page closed while it looked.
        }
        catch (Exception ex)
        {
            // Only for show: the page goes on with its plain line.
            Logger.LogWarning(ex, "The live view of {Subject} stopped", Subject);
            await InvokeAsync(CloseAsync);
        }
    }

    /// <summary>Looks once; false when there is nothing left to watch.</summary>
    private async Task<bool> StepAsync(CancellationToken ct)
    {
        var preview = stored ? null : Previews.Read(Subject, attempt, version);
        preview = CanEdit ? preview : preview?.WithoutDirections();
        if (!visible)
        {
            // An ended search is the page's to show: it reads the stored holds.
            if (preview is null or { Stage: RecognitionPreviewStage.Failed or RecognitionPreviewStage.Done })
            {
                waited |= preview is null or { Stage: RecognitionPreviewStage.Failed };
                return true;
            }

            (visible, shownPhoto) = (true, PhotoUrl);
            StateHasChanged();
            await OnShown.InvokeAsync(true);
        }
        else if (!stored && preview is null or { Stage: RecognitionPreviewStage.Failed })
        {
            // It failed, and the page says so. Another attempt is shown when it comes.
            await CloseAsync();
            return true;
        }

        try
        {
            return await HandOverAsync(preview, ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return true;
        }
    }

    private async Task<bool> HandOverAsync(RecognitionPreview? preview, CancellationToken ct)
    {
        // Each call has its own time, so that a slow line gets one step further with every look.
        module ??= await AskAsync(AnswerWithin, t => Js.InvokeAsync<IJSObjectReference>("import", t, "/js/live-recognition.js"), ct);
        view ??= await AskAsync(AnswerWithin, t => module.InvokeAsync<IJSObjectReference>("attach", t, root), ct);
        var isNew = preview is not null && (preview.Attempt != attempt || preview.Version > version);
        var update = isNew ? LiveRecognitionUpdate.Of(preview!, ComesBack(preview!)) : null;
        var state = await AskAsync(
            AnswerWithin + ((update?.Holds.Count ?? 0) * AnswerPerHold), t => view.InvokeAsync<string>("update", t, update), ct);

        // Only now: what did not reach the browser is read and sent again.
        if (preview is not null)
        {
            (attempt, version, found) = (preview.Attempt, preview.Version, preview.HoldCount);
            stored = preview.Stage == RecognitionPreviewStage.Done;
        }

        if (state == "broken")
        {
            await CloseAsync();
            return false;
        }

        hidden = state == "hidden";
        ended = stored && state == "ended";
        if (ended)
        {
            StateHasChanged();
        }

        return !ended;
    }

    private static async Task<T> AskAsync<T>(TimeSpan within, Func<CancellationToken, ValueTask<T>> ask, CancellationToken ct)
    {
        using var answer = CancellationTokenSource.CreateLinkedTokenSource(ct);
        answer.CancelAfter(within);
        return await ask(answer.Token);
    }

    /// <summary>Whether somebody opened the page in the middle of the search. Who waited for its start sees it all, however fast it was.</summary>
    private bool ComesBack(RecognitionPreview preview) =>
        attempt is null && !waited && preview.Stage != RecognitionPreviewStage.Detecting;

    private async Task CloseAsync()
    {
        if (visible)
        {
            (visible, stored, ended, hidden, waited, attempt, version) = (false, false, false, false, true, null, 0);
            StateHasChanged();
            await OnShown.InvokeAsync(false);
        }

        // Last: a browser that does not answer must not keep the page from showing what it has.
        await DropViewAsync();
    }

    private async Task DropViewAsync()
    {
        var old = view;
        view = null;
        try
        {
            if (old is not null)
            {
                await old.InvokeVoidAsync("dispose", AnswerWithin);
                await old.DisposeAsync();
            }
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException)
        {
            // The browser is gone, and the view with it.
        }
    }
}
