// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The editor on a photo that is not a wall (Wall Training): only the tools that shape, colour and name holds. Off by
/// default, so every wall page keeps all its tools.
/// </summary>
public partial class WallPhotoEditor
{
    /// <summary>
    /// Hides what only makes sense on a wall: virtual holds, marking holds changed or unchanged, and the wall border.
    /// </summary>
    [Parameter]
    public bool HoldsOnly { get; set; }

    /// <summary>Beside <see cref="HoldsOnly"/>: the Pull tool and the pull directions stay (Wall Training's photos).</summary>
    [Parameter]
    public bool WithPull { get; set; }

    /// <summary>
    /// Merges and splits through this instead of the wall's service: a host whose holds are not hold rows (Wall
    /// Training's draft). Null, the default, uses the wall's.
    /// </summary>
    [Parameter]
    public IHoldMergeSplitService? MergeSplitOverride { get; set; }

    /// <summary>
    /// Centres and zooms the photo onto this hold, without selecting or changing it (Wall Training's "next hold not
    /// checked"): once per new <see cref="FocusHoldId"/> or <see cref="FocusRequest"/>. Null, the default, does nothing.
    /// </summary>
    [Parameter]
    public Guid? FocusHoldId { get; set; }

    /// <summary>Raised by the host for every request, so the same hold can be centred again.</summary>
    [Parameter]
    public int FocusRequest { get; set; }

    /// <summary>Highlights of the host's own, before the editor's (Wall Training's "Not checked yet"). Only the new face has them.</summary>
    [Parameter]
    public IReadOnlyList<WallHighlight> MoreHighlights { get; set; } = [];

    /// <summary>What the host asks about the picked hold, on its card (Wall Training's "Right"). Null, the default, asks nothing.</summary>
    [Parameter]
    public Func<Hold, RenderFragment?>? HoldQuestion { get; set; }

    /// <summary>The picked hold, for a host whose question was answered on a card that was still the hold's before.</summary>
    public Guid? PickedHoldId => _selectedHoldId;

    private (Guid Id, int Request)? focused;

    /// <summary>The host's highlights without the holds that were deleted here and not saved yet: the walk goes on after them.</summary>
    private IEnumerable<WallHighlight> HostHighlights
    {
        get
        {
            if (MoreHighlights.Count == 0)
            {
                return [];
            }

            var there = Holds.Select(h => h.Id).ToHashSet();
            return MoreHighlights.Select(m => m with { Chips = [.. m.Chips.Select(c => c with { Holds = [.. c.Holds.Where(there.Contains)] })] });
        }
    }

    private bool WallHoldToolsAvailable => HoldToolsAvailable && !HoldsOnly;

    private bool HasPull => !HoldsOnly || WithPull;

    private async Task FocusRequestedHoldAsync()
    {
        if (FocusHoldId is not { } id || focused == (id, FocusRequest) || Holds.FirstOrDefault(h => h.Id == id) is not { } hold)
        {
            return;
        }

        var zoom = Math.Clamp(0.12 / Math.Max(hold.Radius, 0.004), 2.0, 6.0);
        await JS.InvokeVoidAsync("bwViewport.centerOn", _viewportRef, hold.X, hold.Y, zoom);

        // Only once the photo moved: a call that failed (a stale element after a reconnect) is tried on the next render.
        focused = (id, FocusRequest);
    }
}
