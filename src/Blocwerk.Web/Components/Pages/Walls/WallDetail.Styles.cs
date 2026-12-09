// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>The wall's styles and hold types, built-in and its own, as the browse cards and the list's bar name them.</summary>
public partial class WallDetail
{
    private BoulderStyleCatalog _styleCatalog = BoulderStyleCatalog.BuiltIn;
    private BoulderHoldTypeCatalog _holdTypeCatalog = BoulderHoldTypeCatalog.BuiltIn;

    [Inject]
    private IWallStyleService WallStyles { get; set; } = default!;

    [Inject]
    private IWallHoldTypeService WallHoldTypes { get; set; } = default!;

    private async Task LoadStylesAsync()
    {
        _styleCatalog = await WallStyles.GetCatalogAsync(WallId);
        _holdTypeCatalog = await WallHoldTypes.GetCatalogAsync(WallId);
    }
}
