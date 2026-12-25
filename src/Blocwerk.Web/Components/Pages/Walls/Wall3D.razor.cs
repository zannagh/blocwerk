// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Geometry.View3D;
using Blocwerk.Web.State.Live;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// The opt-in 3D view of a wall with a solved glyph geometry model: facets, markers and holds (as
/// their real outlines) in millimetres, rendered by <see cref="Shared.Wall3DStage"/>.
/// <c>?boulder={id}</c> highlights one boulder's holds; <c>?mode=schematic|photos|photoreal</c> picks
/// the start mode (schematic by default).
/// </summary>
public partial class Wall3D
{
    private const string InAppFrame = "app";
    private Wall3DViewResult? _result;
    private (Guid Wall, string? Token, Guid? Boulder)? _loaded;

    [Parameter]
    public Guid WallId { get; set; }

    [Parameter]
    public string? ShareToken { get; set; }

    [SupplyParameterFromQuery(Name = "boulder")]
    public Guid? BoulderId { get; set; }

    [SupplyParameterFromQuery(Name = "mode")]
    public string? Mode { get; set; }

    /// <summary>"Show on wall": <c>?at=facet:a:b:h</c> marks that spot and looks at it (see <see cref="Shared.WallSpot"/>).</summary>
    [SupplyParameterFromQuery(Name = "at")]
    public string? At { get; set; }

    /// <summary><c>?frame=app</c> on a public wall leaves out the ways to the site's other pages, for a visitor who reads it in the app.</summary>
    [SupplyParameterFromQuery(Name = "frame")]
    public string? Frame { get; set; }

    [Inject]
    private IWall3DViewService ViewService { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    [Inject]
    private IKioskContext KioskContext { get; set; } = null!;

    /// <summary>
    /// A 3D view session the app opened (a visit of 3D scope): it may reach no other page, so the back link is left out.
    /// </summary>
    private bool ViewerOnly => InApp || (KioskViewing.IsVisitor(KioskContext) && KioskContext.VisitorScope == WallVisitScope.View3D);

    // A visitor's view inside the app, which has its own way back.
    private bool InApp => IsPublicGuest && Frame == InAppFrame;

    private string SharedSuffix => string.IsNullOrEmpty(ShareToken) ? string.Empty : $"/shared/{Uri.EscapeDataString(ShareToken)}";

    private string BackUrl => BoulderId is { } b && _result?.View?.BoulderId == b
        ? $"/walls/{WallId}/boulders/{b}{SharedSuffix}"
        : $"/walls/{WallId}{SharedSuffix}";

    private string BackLabel => BoulderId is not null && _result?.View?.BoulderId is not null ? "Back to boulder" : "Back to wall";

    private string StatusMessage => _result?.Status switch
    {
        Wall3DViewStatus.NoGeometry => "This wall has no measured 3D model yet.",
        Wall3DViewStatus.InvalidGeometry => "This wall's 3D model could not be read.",
        Wall3DViewStatus.UnderMaintenance => "This wall is currently being updated. Please check back in a little while.",
        _ => "Wall not found.",
    };

    private Shared.WallSpot? Spot => Shared.WallSpot.Parse(At);

    private (Guid Wall, string? Token, Guid? Boulder) Key => (WallId, ShareToken, BoulderId);

    // Route data is loaded here, not in OnInitializedAsync: enhanced navigation between two walls
    // (same route template) keeps this component alive and only swaps the parameters. The stage
    // remounts when the view instance changes.
    protected override async Task OnParametersSetAsync()
    {
        if (_loaded == Key)
        {
            return;
        }

        _loaded = Key;
        _result = null;
        feed?.Dispose();
        feed = null;
        if (await DecideGuestAsync(WallId))
        {
            canReviewLinks = false;
            correction = null;
            if (RendererInfo.IsInteractive)
            {
                var key = Key;
                var page = await PublicReader.ReadAsync(WallId, BoulderId);
                if (key == Key)
                {
                    GuestPage = page;
                    _result = page?.Model;
                    if (page is null)
                    {
                        EndPublicView();
                    }
                }
            }

            return;
        }

        OpenFeed();
        await ReloadAsync();
    }

    /// <summary>
    /// Builds the view for the current wall; a build that returns after the page moved on to another wall
    /// (or boulder) is dropped, so a slow build of the previous one never replaces the current one. With
    /// <paramref name="keepSameModel"/> (a live rebuild) a view of the same active model keeps the mounted stage.
    /// </summary>
    private async Task ReloadAsync(bool keepSameModel = false)
    {
        var key = Key;
        var built = 0;
        try
        {
            // Assigned in the commit: the feed may apply a held batch (a nested rebuild) before LoadAsync returns,
            // and an assignment after it would put this older build back over the newer one.
            await BuildTaggedAsync(() => ViewService.BuildAsync(key.Wall, key.Boulder, key.Token), result =>
            {
                if (_loaded == key && !(keepSameModel && Wall3DViewIdentity.SameModel(_result, result)))
                {
                    _result = result;
                    built = ++buildEpoch;
                }
            });

            if (built != 0 && built == buildEpoch)
            {
                await LoadCorrectionAsync(key);
            }
        }
        catch (UnauthorizedAccessException)
        {
            if (_loaded == key)
            {
                // Same as the wall page: an anonymous visitor without a share link signs in first.
                Navigation.NavigateTo("/account/login", replace: true);
            }
        }
    }
}
