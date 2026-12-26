// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Web.Components.Pages.Public;

/// <summary>Who gets a member's buttons with the sign-in pill on the static pages for visitors.</summary>
internal static class SignedOutVisitor
{
    /// <summary>True for somebody signed out, but not on a wall's tablet or in a visit by link: those have their own notices.</summary>
    /// <param name="http">The request, as a static page has it.</param>
    /// <returns>Whether to draw the buttons.</returns>
    public static bool Is(HttpContext? http) =>
        http?.User.Identity?.IsAuthenticated != true
        && (http?.RequestServices?.GetService<IKioskContext>() is not { } kiosk || (!kiosk.IsKiosk && !KioskViewing.IsVisitor(kiosk)));
}
