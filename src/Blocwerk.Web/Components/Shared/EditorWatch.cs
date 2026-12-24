// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// Writes what fails in the browser while a wall is edited into the server's log (editor-watch.js). Shows nothing. The text
/// comes from the browser, so it is cut, kept on one line, and limited in number.
/// </summary>
public sealed class EditorWatch : ComponentBase, IAsyncDisposable
{
    private const int Most = 10;
    private const int LongestText = 300;

    private DotNetObjectReference<EditorWatch>? self;
    private bool? told;
    private int reports;

    /// <summary>The wall of the page.</summary>
    [Parameter]
    [EditorRequired]
    public Guid WallId { get; set; }

    /// <summary>Whether its editor is open.</summary>
    [Parameter]
    public bool Editing { get; set; }

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private BlocwerkSettings Settings { get; set; } = default!;

    [Inject]
    private ILogger<EditorWatch> Logger { get; set; } = default!;

    private string Face => Settings.NewEditorWalls.Has(WallId) ? "new" : "old";

    /// <summary>A script failed, from editor-watch.js.</summary>
    /// <param name="message">What the browser says.</param>
    /// <param name="where">The file and the line.</param>
    [JSInvokable]
    public void ScriptFailed(string message, string where)
    {
        if (++reports <= Most)
        {
            Logger.LogError(
                "A script failed in the {Face} wall editor on wall {WallId}: {Message} at {Where}", Face, WallId, OneLine(message), OneLine(where));
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (told == true)
        {
            await TryAsync(async () => await JS.InvokeVoidAsync("bwEditorWatch.editing", (object?)null));
        }

        self?.Dispose();
    }

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            self = DotNetObjectReference.Create(this);
            await TryAsync(async () =>
            {
                if (Guid.TryParse(await JS.InvokeAsync<string?>("bwEditorWatch.start", self), out var lost))
                {
                    Logger.LogError(
                        "The page of the {Face} wall editor on wall {WallId} was gone without having been left: a crash of the browser's tab, or its memory ran out",
                        Settings.NewEditorWalls.Has(lost) ? "new" : "old",
                        lost);
                }
            });
        }

        if (told != Editing && (Editing || told is not null))
        {
            told = Editing;
            await TryAsync(async () => await JS.InvokeVoidAsync("bwEditorWatch.editing", Editing ? WallId.ToString() : null));
        }
    }

    private static string OneLine(string? text) =>
        new([.. (text ?? string.Empty).Take(LongestText).Select(c => char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c)]);

    private static async Task TryAsync(Func<Task> call)
    {
        try
        {
            await call();
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException or InvalidOperationException)
        {
            // The browser is gone.
        }
    }
}
