// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Web.Endpoints;

namespace Blocwerk.Web.Access;

/// <summary>
/// Where "the app" begins, for the landing pages' "Open the app" and for <c>/open</c>, the installed apps' start: a
/// signed-out visitor goes to what a guest can browse, as the walls list would only send them to sign-in; everybody else,
/// a wall's tablet and a visit included, goes to the walls list.
/// </summary>
public static class OpenAppEntry
{
    /// <summary>The walls list.</summary>
    public const string Walls = "/walls";

    /// <summary>What a guest can browse.</summary>
    public const string GuestBrowse = "/public/walls";

    /// <summary>Whether this reader starts at <see cref="GuestBrowse"/>. The kiosk context is read as it is now.</summary>
    /// <param name="signedIn">Whether somebody is signed in.</param>
    /// <param name="guests">Whether there is anything a guest can browse; asked about a stranger only.</param>
    /// <param name="kiosk">Tells a tablet or a visitor from a stranger.</param>
    /// <returns>True for a stranger who has something to browse.</returns>
    public static bool IsGuestBrowse(bool signedIn, GuestWalls guests, IKioskContext kiosk) =>
        !signedIn && guests.Available && !kiosk.IsKiosk && !KioskViewing.IsVisitor(kiosk);

    /// <summary>The page to start at.</summary>
    /// <param name="guestBrowse">The answer of <see cref="IsGuestBrowse"/>.</param>
    /// <returns>A path of this site.</returns>
    public static string Target(bool guestBrowse) => guestBrowse ? GuestBrowse : Walls;
}
