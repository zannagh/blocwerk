// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Public;
using Blocwerk.Web.Components.Pages.Walls.BoulderPage;

namespace Blocwerk.Core.Tests;

/// <summary>A signed-in member's boulder page with nothing but a boulder, for what its readers do on their own.</summary>
internal sealed class LoneBoulderRoute(Boulder boulder) : IBoulderPageRoute
{
    public Guid WallId => boulder.WallId;

    public Guid BoulderId => boulder.Id;

    public string? ShareToken => null;

    public Boulder? Boulder => boulder;

    public PublicGuestPage? Guest => null;

    public bool IsPublicGuest => false;
}
