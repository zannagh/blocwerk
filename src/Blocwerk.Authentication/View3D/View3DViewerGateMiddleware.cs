// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Authentication.View3D;

/// <summary>
/// Holds a 3D view session (a visit of <see cref="WallVisitScope.View3D"/> scope) to what <see cref="View3DViewerPaths"/>
/// allows: its wall's 3D page, that wall's 3D data and the circuit. Every other page, wall and API answers 403. Runs
/// after <c>KioskRestrictionMiddleware</c>, which primes the kiosk context the visit is read from.
/// </summary>
/// <remarks>
/// The pages are rendered per page (no global interactivity), so every navigation is an HTTP request that passes here.
/// Inside the circuit the session is anonymous, so every write, the correction mode and the hold-link review refuse it.
/// </remarks>
public sealed class View3DViewerGateMiddleware(RequestDelegate next)
{
    /// <summary>What a refused request answers.</summary>
    public const string RefusedMessage = "This session only shows one wall in 3D. Open Blocwerk in the app or a browser to see more.";

    public async Task InvokeAsync(HttpContext context, IKioskContext kioskContext)
    {
        await kioskContext.InitializeAsync();
        if (KioskViewing.IsVisitor(kioskContext)
            && kioskContext.VisitorScope == WallVisitScope.View3D
            && !View3DViewerPaths.Allows(context.Request, kioskContext.VisitorWallId!.Value))
        {
            await View3DRefusal.WriteAsync(context, RefusedMessage);
            return;
        }

        await next(context);
    }
}
