// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Walls.BoulderPage;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <content>
/// What the page knows about its viewer, the state of the wall it shows and the panels. Made at first use: a first load
/// starts before <c>OnInitialized</c>.
/// </content>
public partial class BoulderDetail : IBoulderPageRoute
{
    private readonly BoulderViewer _viewer = new();
    private BoulderShownHolds? _shownHolds;
    private BoulderPanelView? _panelView;

    [Inject]
    private IPhotoShapeReader PhotoShapes { get; set; } = null!;

    Boulder? IBoulderPageRoute.Boulder => _boulder;

    PublicGuestPage? IBoulderPageRoute.Guest => GuestPage;

    bool IBoulderPageRoute.IsPublicGuest => IsPublicGuest;

    private BoulderShownHolds ShownHolds =>
        _shownHolds ??= new(this, BoulderService, WallService, WallPanelService, AssetHashes, Cache, Logger);

    private BoulderPanelView PanelView =>
        _panelView ??= new(this, ShownHolds, BoulderService, WallPanelService, PhotoShapes, Logger);
}
