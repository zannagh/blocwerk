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

    protected string PublicEndText => PublicReader.Limited
        ? "Too many page loads from this address. Wait a minute and reload."
        : "This wall isn't public any more";

    protected string GuestAccessLabel => IsPublicGuest && PublicReader.SignedIn ? "Request access" : "Sign in";

    /// <summary>A guest of the public wall who is not signed in: their buttons bring the sign-in pill.</summary>
    protected bool IsVisitorSignedOut => IsPublicGuest && !PublicReader.SignedIn;

    private int decision;

    protected string GuestAccessHref(Guid wall) => IsPublicGuest && PublicReader.SignedIn ? $"/walls/{wall}/request-access" : "/account/login";

    // Only the newest decision is applied: an older route's answer that arrives late changes nothing.
    protected async Task<bool> DecideGuestAsync(Guid wall)
    {
        GuestPage = null;
        PublicAccessLost = false;
        var turn = ++decision;
        var guest = await PublicReader.IsGuestAsync(wall);
        if (turn == decision)
        {
            IsPublicGuest = guest;
        }

        return IsPublicGuest;
    }

    protected void EndPublicView()
    {
        GuestPage = null;
        PublicAccessLost = true;
    }
}
