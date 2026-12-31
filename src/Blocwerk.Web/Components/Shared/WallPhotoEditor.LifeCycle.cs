// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared.Toolbar;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The wall editor from its first render to its disposal.</summary>
public partial class WallPhotoEditor
{
    public WallPhotoEditor()
    {
        _zoomState = new ViewportZoomState(() => InvokeAsync(StateHasChanged));

        // The editor has always opened in Add; the shared tool state's zero value is None, so the
        // opening tool is stated here rather than left to the enum's default.
        tools.SetTool(HoldTouchupTool.Add);
    }

    // Toolbar placement, resolved before the first render so the toolbar is never drawn in the wrong
    // shape. Two passes, two sources — both of which are the SAME cookie:
    //   * static/prerender pass: the cookie comes off the request, so the first paint is already
    //     correct (this is why the pref is a cookie and not localStorage);
    //   * interactive pass (circuit activation, or the editor being switched on later by the pencil
    //     FAB): read it through bwPrefs. Never from HttpContext here: inside a circuit the accessor can
    //     still return the request that started the circuit, whose cookies are as old as the circuit,
    //     so a placement changed on the profile page after that was ignored until a full reload.
    // Awaiting the interop here rather than in OnAfterRenderAsync is the point — a render that has
    // already happened cannot be un-flashed. A failed read simply keeps the top bar.
    protected override async Task OnInitializedAsync()
    {
        if (!RendererInfo.IsInteractive)
        {
            if (HttpContextAccessor.HttpContext is { } context)
            {
                placement = ToolbarPlacementPreference.Parse(
                    context.Request.Cookies[ToolbarPlacementPreference.CookieName]);
                ApplyViewPreference(WallViewPreference.Parse(
                    context.Request.Cookies[WallViewPreference.CookieName]));
            }

            return;
        }

        try
        {
            var stored = await JS.InvokeAsync<string>("bwPrefs.getToolbarPlacement");
            placement = ToolbarPlacementPreference.Parse(stored);

            var view = await JS.InvokeAsync<string>("bwPrefs.getWallView");
            ApplyViewPreference(WallViewPreference.Parse(view));
        }
        catch (Exception)
        {
            /* interop unavailable (circuit torn down, script blocked) — keep the defaults. */
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        CloseHistoryStep();
        await TellUnsavedAsync();

        // The dispatcher is global and last-registered wins, so only an editable instance may claim
        // these letters: WallDetail renders a read-only border-only editor alongside the editing one,
        // and CanEdit flips at runtime when the page enters/leaves edit mode. Hence this lives here
        // rather than behind firstRender.
        if (CanEdit && _keys == null)
        {
            // Left unregistered on purpose: the reconcile below registers it on its first pass,
            // because SetKeysAsync falls back to RegisterAsync while the scope has no token yet.
            _keys = new KeyboardShortcutScope(JS, OnShortcut, KeyGate);
            _keysDeclared = null;
        }
        else if (!CanEdit && _keys != null)
        {
            await _keys.DisposeAsync();
            _keys = null;
            _keysDeclared = null;
        }

        // The conditional keys (ctrl+s, Escape) turn on and off from a dozen places, including async
        // continuations, so the set is reconciled here after every render instead of at each call
        // site — one place, no drift. Guarded on the joined declaration so an unchanged set costs no
        // interop round-trip.
        if (_keys != null)
        {
            var keys = CurrentShortcutKeys();
            var declared = string.Join(',', keys);
            if (declared != _keysDeclared)
            {
                _keysDeclared = declared;
                await _keys.SetKeysAsync(keys);
            }
        }

        // Re-attach every render, unconditionally. setupScroll is idempotent in JS (a no-op once
        // bound to this exact node), so the common case is cheap — but attaching on firstRender
        // ONLY meant a stale ref at that moment (the reconnect / fast re-render race), or a node
        // later replaced by a structural re-render, disabled zoom permanently for this editor.
        try
        {
            if (holdDragRef == null)
            {
                // Keyed, not bound to the element: a re-render that replaces .photo-editor keeps the key.
                holdDragRef = DotNetObjectReference.Create(this);
                await JS.InvokeVoidAsync("wallHoldDrag.register", holdDragKey, holdDragRef);
                await JS.InvokeVoidAsync("wallShapeDrag.register", holdDragKey, holdDragRef);
                await JS.InvokeVoidAsync("wallPullDrag.register", holdDragKey, holdDragRef);
            }

            await JS.InvokeVoidAsync("bwViewport.setupScroll", _viewportRef, _zoomState.Reference);

            // In the read-only view the box is framed to the wall region (_frame), so it pins that
            // region's aspect and scrolls to it once. In edit mode _frame is null: publish the full
            // photo aspect as --fit-aspect only (no inline aspect-ratio) so the box keeps its
            // flex-driven height until the .bw-fullscreen CSS opts in — exactly as before. Gated so
            // the one-time framing scroll is never re-applied on top of the user panning.
            var fitKey = EffectivePhotoUrl + "|" + (_frame == null ? string.Empty : string.Join(",", _frame)) + (HasPhoneFace ? "|phone" : string.Empty);
            if (_fitKey != fitKey)
            {
                _fitKey = fitKey;
                await JS.InvokeVoidAsync("bwViewport.fitBox", _viewportRef, _frame != null, _frame);
                await FillScreenAsync();
            }

            await FocusInitialShapeHoldAsync();
            await FocusRequestedHoldAsync();
            await LoadShownUsageAsync();
            await ShowSharpPictureAsync();
        }
        catch (JSException ex)
        {
            LogScriptFailure(ex);

            // Stale element reference after a re-render/reconnect: allow the next render to retry.
            // Never let it become an unhandled circuit error.
            _fitKey = null;
        }
        catch (JSDisconnectedException)
        {
            // Circuit went away mid-call; nothing to attach to.
            _fitKey = null;
        }
    }

    public void Dispose()
    {
        scanGone = true;
        _zoomState.Dispose();
        holdDragRef?.Dispose();
    }

    /// <summary>Releases the key handler and the zoom state.</summary>
    /// <remarks>
    /// The renderer prefers <see cref="IAsyncDisposable"/> over <see cref="IDisposable"/>, so this
    /// path must release the zoom state too; <see cref="Dispose"/> stays for any other caller.
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        scanGone = true;
        if (_keys != null)
        {
            await _keys.DisposeAsync();
            _keys = null;
        }

        _zoomState.Dispose();
        if (holdDragRef != null)
        {
            try
            {
                await JS.InvokeVoidAsync("wallHoldDrag.unregister", holdDragKey);
                await JS.InvokeVoidAsync("wallShapeDrag.unregister", holdDragKey);
                await JS.InvokeVoidAsync("wallPullDrag.unregister", holdDragKey);
            }
            catch (Exception ex) when (ex is JSDisconnectedException or JSException or OperationCanceledException)
            {
                // The circuit is gone and the page with it.
            }

            holdDragRef.Dispose();
            holdDragRef = null;
        }
    }

    protected override void OnParametersSet()
    {
        // Frame the read-only view to the wall region (border if present, else the holds' bbox) so
        // the photo isn't mostly floor/ceiling. Editing stays uncropped: the editor needs the whole
        // canvas (adding holds outside the border, editing the border itself) and its flex/fullscreen
        // layout doesn't cleanly adopt the region aspect. A null frame renders exactly as before.
        // Border-only editing is uncropped for the same reason — you shape the border over the whole photo.
        _frame = CanEdit || BorderOnly ? null : WallFraming.TryComputeFrame(BorderPoints, Holds);

        // Border-only mode has no tool but the border tool, so open straight in border mode.
        if (BorderOnly)
        {
            SetMode(HoldTouchupTool.Border);
        }

        if (!HasNewFace)
        {
            (chosenHighlight, shownUsage, shownUsageAsked) = (null, null, false);      // the next visit begins without a highlight
            undoSaid = null;                                                           // nor with what was undone in this one
        }
        else if (_showUsage)
        {
            SetMode(_modeBeforeUsage);      // today's usage view was on while the wall was only looked at; here it has no button
        }

        EndHistoryIfHoldsWereReplaced();
        RenewBeforeImage();
        ApplyInitialShapeEdit();

        // Reset the per-panel edit tracking whenever the parent re-scopes this editor to a
        // different subject (a new ResetToken), so a previous panel's unsaved adds/updates/deletes
        // never carry over onto the next panel.
        if (ResetToken != _lastResetToken)
        {
            _lastResetToken = ResetToken;
            ForgetShownUsage();
            _addedHolds.Clear();
            _updatedHoldIds.Clear();
            circleResetIds.Clear();
            restackedIds.Clear();
            _deletedHoldIds.Clear();
            _markChangedHoldIds.Clear();
            setBeforeMark.Clear();
            handChoices.Clear();
            _snapshotHolds = null;
            _selectedHoldId = null;
            EndHistory();
        }
    }
}
