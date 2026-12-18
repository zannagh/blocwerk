// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Public;
using Blocwerk.Shared.Ui.Overlay;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Public;

/// <summary>The data and drawing rules of <c>PublicBoulderPage</c>: which panels the boulder is on, and its holds' colours.</summary>
public partial class PublicBoulderPage
{
    private PublicBoulderView? view;
    private HashSet<Guid> boulderHolds = [];
    private HashSet<Guid> feet = [];
    private Dictionary<Guid, (HoldType Type, HoldUsage Usage)> roles = [];

    /// <summary>The wall.</summary>
    [Parameter]
    public Guid WallId { get; set; }

    /// <summary>The boulder.</summary>
    [Parameter]
    public Guid BoulderId { get; set; }

    /// <summary>The request, to answer 404 for a boulder that is not public.</summary>
    [CascadingParameter]
    public HttpContext? Http { get; set; }

    [Inject]
    private PublicWallPages Pages { get; set; } = default!;

    [Inject]
    private ICurrentUserService CurrentUser { get; set; } = default!;

    protected override async Task OnInitializedAsync()
    {
        view = await Pages.BoulderAsync(WallId, BoulderId, await ViewerAsync());

        // Never kept: the page carries a visit's token, and the wall may go private at any moment.
        if (Http is not null)
        {
            Http.Response.Headers.CacheControl = "no-store";
            if (view is null)
            {
                Http.Response.StatusCode = StatusCodes.Status404NotFound;
            }
        }

        if (view is null)
        {
            return;
        }

        roles = view.Boulder.Holds.ToDictionary(h => h.HoldId, h => (Parse(h.Type, HoldType.Normal), Parse(h.Usage, HoldUsage.HandAndFoot)));
        boulderHolds = [.. roles.Keys];
        feet = [.. roles.Where(r => r.Value.Usage == HoldUsage.FootOnly).Select(r => r.Key)];
    }

    // The panels with a photo that hold at least one of the boulder's holds, in their grid order.
    private IEnumerable<WallDocumentPanel> Panels() =>
        view!.Wall.Panels
            .Where(p => AssetUrls.IsSha(p.Sha) && view.Holds.Any(h => h.PanelId == p.Id && boulderHolds.Contains(h.Id)))
            .OrderBy(p => p.Row).ThenBy(p => p.Col);

    private List<HoldsDocumentHold> HoldsOn(Guid panelId) => view!.Holds.Where(h => h.PanelId == panelId).ToList();

    private (string Fill, string Stroke) ColorOf(Guid holdId)
    {
        var (type, usage) = roles.GetValueOrDefault(holdId, (HoldType.Normal, HoldUsage.HandAndFoot));
        return (BoulderHoldColors.FillFor(type, usage), BoulderHoldColors.Outline(type, usage));
    }

    private static T Parse<T>(string value, T fallback)
        where T : struct, Enum => Enum.TryParse<T>(value, ignoreCase: true, out var parsed) ? parsed : fallback;

    // A signed-in reader's blocks still apply to what they see; nobody signed in is no viewer.
    private async Task<Guid?> ViewerAsync()
    {
        try
        {
            return (await CurrentUser.GetCurrentUserAsync()).Id;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
