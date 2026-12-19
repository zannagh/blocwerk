// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>Shared by the four interactive wall routes. Only the server selects the public branch.</summary>
public abstract class GuestWallComponent : ComponentBase
{
    [Inject]
    protected PublicGuestReader PublicReader { get; set; } = null!;

    protected PublicGuestPage? GuestPage { get; set; }

    protected bool IsPublicGuest { get; private set; }

    protected bool PublicAccessLost { get; private set; }

    protected async Task<bool> DecideGuestAsync(Guid wall, string? token)
    {
        GuestPage = null;
        PublicAccessLost = false;
        IsPublicGuest = await PublicReader.IsGuestAsync(wall, token);
        return IsPublicGuest;
    }

    protected void EndPublicView()
    {
        GuestPage = null;
        PublicAccessLost = true;
    }
}
