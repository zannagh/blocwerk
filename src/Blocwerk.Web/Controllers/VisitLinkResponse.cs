// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Visits;

namespace Blocwerk.Web.Controllers;

/// <summary>A visitor link as its landing page shows it.</summary>
/// <param name="State">Invalid, Expired, Used, Open, GoToWall or SignedIn (<see cref="VisitLandingState"/>).</param>
/// <param name="WallId">The wall, once the caller may go there (GoToWall); null otherwise, an open link's too.</param>
/// <param name="WallName">The wall's name, as the landing page names it ("You're invited to visit …"); null otherwise.</param>
/// <param name="ExpiresAt">When the link (or, once started, the visit) ends; null when the page does not say.</param>
/// <param name="Antiforgery">While the link can be used: the header and token to send with <c>start</c>.</param>
public sealed record VisitLinkResponse(
    string State, Guid? WallId, string? WallName, DateTimeOffset? ExpiresAt, VisitAntiforgery? Antiforgery = null)
{
    /// <summary>
    /// The answer for <paramref name="link"/> in <paramref name="state"/>, showing what the landing page shows: an open link
    /// names its wall but never gives its id to somebody who has not used it; the id comes with GoToWall only.
    /// </summary>
    public static VisitLinkResponse From(VisitLinkLookup link, VisitLandingState state) => state switch
    {
        VisitLandingState.Open => new(state.ToString(), null, link.WallName, link.ExpiresAt),
        VisitLandingState.GoToWall => new(state.ToString(), link.WallId, link.WallName, link.ExpiresAt),
        _ => new(state.ToString(), null, null, null),
    };
}
