// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Holds;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The keys of the wall editor: which it claims, and what each one does.</summary>
public partial class WallPhotoEditor
{
    // ---- keyboard shortcuts (canonical keymap: Components/Pages/Help/KeyboardShortcuts.razor) ----
    private KeyboardShortcutScope? _keys;

    // The comma-joined key set last handed to JS, so the reconcile below only pays for an interop
    // round-trip when the declaration actually changed.
    private string? _keysDeclared;

    // Always declared: the dispatcher preventDefaults a key the moment a scope DECLARES it, and
    // none of these has a browser default worth preserving (letters, digits, brackets and the zoom
    // keys do nothing in an unfocused document), so swallowing them unconditionally is harmless and
    // cheaper than churning the declaration per tool. Availability is still decided per keystroke
    // below, mirroring each button's own gate.
    private static readonly string[] AlwaysShortcutKeys =
    [
        "a", "m", "s", "p", "e", "n", "d", "b", "t", "u", "k", "j", "c", "x", "w",
        "l", "o", "r", "i",
        "f", "v",
        "1", "2", "3", "4", "5", "6", "7", "8", "9", "[", "]",
        "+", "-", "0",
    ];

    /// <summary>
    /// The keys live right now. Ctrl/Cmd+S and Escape are conditional because declaring them is
    /// what suppresses the browser's own behaviour: an always-declared Ctrl+S would block the
    /// browser's Save even with nothing pending, and an always-declared
    /// Escape would swallow the reflex that dismisses prompts elsewhere on the page.
    /// </summary>
    private string[] CurrentShortcutKeys()
    {
        var keys = new List<string>(AlwaysShortcutKeys.Length + 2);
        keys.AddRange(AlwaysShortcutKeys);

        // Exactly the gate the save button uses, so the key is claimed only while that button
        // is on screen and would act.
        if (_pendingChanges > 0)
        {
            keys.Add("ctrl+s");
        }

        // Always in the new face, also with nothing to undo: Safari would bring back a closed tab instead.
        if (UndoOffered)
        {
            keys.Add("ctrl+z");
            keys.Add("ctrl+shift+z");
        }

        // After the discard removal below, cancelling a sub-mode is the ONLY thing Escape does.
        if (HasCancellableSubMode())
        {
            keys.Add("Escape");
        }

        return [.. keys];
    }

    private async Task OnShortcut(string key)
    {
        if (!TryToolShortcut(key) && !TryPaintShortcut(key) && !TryShapeStrokeShortcut(key) && !TryEscape(key))
        {
            await HandleAsyncShortcut(key);
        }

        // L / I / O flip an overlay from inside a synchronous handler; persisting once here keeps
        // those three cases free of async plumbing and is a no-op when nothing moved.
        await SaveViewPreferenceAsync();

        // The callback arrives from JS, outside any Blazor UI event, so nothing renders for us.
        StateHasChanged();
    }

    /// <summary>
    /// Mode switches. Every case repeats the visibility gate of the button it mirrors, so a key
    /// whose tool is not on the toolbar in this configuration falls through as a no-op.
    /// </summary>
    private bool TryToolShortcut(string key)
    {
        // The other tools are not in its bar.
        if (Page?.Tools is not null && key is not ("s" or "t" or "l"))
        {
            return false;
        }

        var tools = CanEdit && !BorderOnly;
        switch (key)
        {
            case "a" when tools: SetMode(HoldTouchupTool.Add); return true;
            case "m" when tools: SetMode(HoldTouchupTool.Move); return true;
            case "s" when tools: SetMode(HoldTouchupTool.Shape); return true;
            case "p" when tools: SetMode(HoldTouchupTool.Paint); return true;
            // "p" is Paint here and "i" is the incomplete filter, so the pipette takes "e" for eyedropper.
            case "e" when tools: SetMode(HoldTouchupTool.Pipette); return true;
            case "n" when tools: SetMode(HoldTouchupTool.Name); return true;
            case "d" when tools: SetMode(HoldTouchupTool.Delete); return true;
            case "t" when tools: SetMode(HoldTouchupTool.ShapeTilt); return true;
            case "w" when tools && !HoldsOnly: SetMode(HoldTouchupTool.Pull); return true;
            case "c" when tools && !HoldsOnly: SetMode(HoldTouchupTool.MarkUnchanged); return true;
            case "x" when tools && !HoldsOnly: SetMode(HoldTouchupTool.MarkChanged); return true;
            case "k" when tools && !HoldsOnly: SetMode(HoldTouchupTool.MakeActual); return true;
            case "j" when tools && !HoldsOnly: SetMode(HoldTouchupTool.JoinVirtual); return true;
            case "b" when CanEdit && CanEditShape: SetMode(HoldTouchupTool.Border); return true;
            case "f" when tools && MergeSplitAvailable: SetMode(HoldTouchupTool.MergeHolds); return true;
            case "v" when tools && MergeSplitAvailable: SetMode(HoldTouchupTool.SplitHold); return true;
            case "l": _showNames = !_showNames; return true;
            case "i" when CanEdit && !HasNewFace: CycleIncompleteCriteria(); return true;
            case "o" when (tools && !HoldsOnly) || (BorderOnly && CanEditShape): _showBorder = !_showBorder; return true;
            default: return false;
        }
    }

    /// <summary>
    /// Paint-colour picking. Bound to the swatch bar, which only exists in Paint mode, so the keys
    /// stay inert elsewhere instead of silently changing a colour the user cannot see.
    /// </summary>
    private bool TryPaintShortcut(string key)
    {
        if (!CanEdit || _mode != HoldTouchupTool.Paint)
        {
            return false;
        }

        var palette = HoldPalette.All;
        if (key.Length == 1 && key[0] >= '1' && key[0] <= '9')
        {
            var idx = key[0] - '1';
            if (idx < palette.Count)
            {
                _paintColor = palette[idx].Key;
            }

            return true;
        }

        if (key != "[" && key != "]")
        {
            return false;
        }

        var current = 0;
        for (var i = 0; i < palette.Count; i++)
        {
            if (palette[i].Key == _paintColor)
            {
                current = i;
                break;
            }
        }

        var step = key == "]" ? 1 : -1;
        _paintColor = palette[(current + step + palette.Count) % palette.Count].Key;
        return true;
    }

    private async Task HandleAsyncShortcut(string key)
    {
        switch (key)
        {
            case "u" when OnRequestHoldUsage != null:
                await (HasNewFace ? ToggleHighlightAsync(WallUsageHighlight.Key) : ToggleUsageMode());
                break;
            case "i" when HasNewFace:
                await ToggleHighlightAsync(WallDetailsHighlights.MissingKey);
                break;
            case "r" when CanEdit && !BorderOnly && OnRedetectRequested.HasDelegate && !_isDetecting:
                await OnRedetect();
                break;
            case "ctrl+s" when CanEdit && _pendingChanges > 0:
                await SaveChanges();
                break;
            case "ctrl+z" when UndoOffered:
                await UndoAsync();
                break;
            case "ctrl+shift+z" when UndoOffered:
                await RedoAsync();
                break;
            case "+":
            case "-":
            case "0":
                await ZoomByKey(key);
                break;
        }
    }

    /// <summary>
    /// Zoom goes straight back out to JS: viewport.js is the sole authority for the transform, and
    /// mirroring the level into Blazor state would let a late render stomp what JS already applied.
    /// </summary>
    private async Task ZoomByKey(string key)
    {
        try
        {
            if (key == "0")
            {
                await JS.InvokeVoidAsync("bwViewport.zoomTo", _viewportRef, 1.0);
            }
            else
            {
                await JS.InvokeVoidAsync("bwViewport.zoomBy", _viewportRef, key == "+" ? 1.25 : 1 / 1.25);
            }
        }
        catch (JSException)
        {
            // Stale element reference (re-render/reconnect race): the next keystroke retries.
        }
        catch (JSDisconnectedException)
        {
            // Circuit gone; there is no viewport left to zoom.
        }
    }
}
