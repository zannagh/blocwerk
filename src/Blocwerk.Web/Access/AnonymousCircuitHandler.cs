// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Blocwerk.Web.Access;

/// <summary>
/// Stamps the circuit of a signed-out visitor of a share or public wall page as anonymous (<see cref="AnonymousRequestMark"/>), so a handler
/// that page renders cannot save: a circuit has its own scope, which the request middleware never touches. The mark follows
/// the page: it is set while the circuit shows a share or public wall page and lifted when the visitor goes to any other page, which may
/// need to write (sign-in, joining). A kiosk tablet and a visitor link are never stamped.
/// </summary>
public sealed class AnonymousCircuitHandler(
    AnonymousRequestMark mark,
    NavigationManager navigation,
    AuthenticationStateProvider authentication,
    IKioskContext kiosk) : CircuitHandler, IDisposable
{
    private bool subscribed;
    private bool stranger;

    /// <inheritdoc />
    public override async Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        // Who the circuit belongs to does not change while it lives (signing in loads a new page), so it is read once and
        // every later navigation is judged at once, with no window in which a share or public wall page runs unmarked.
        var state = await authentication.GetAuthenticationStateAsync();
        await kiosk.InitializeAsync();
        stranger = state.User.Identity?.IsAuthenticated != true && !kiosk.IsKiosk && kiosk.VisitorExpiresAt is null;
        if (!subscribed)
        {
            subscribed = true;
            navigation.LocationChanged += OnLocationChanged;
        }

        Update();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (subscribed)
        {
            navigation.LocationChanged -= OnLocationChanged;
        }
    }

    private void OnLocationChanged(object? sender, Microsoft.AspNetCore.Components.Routing.LocationChangedEventArgs e) => Update();

    private void Update()
    {
        var path = new PathString("/" + navigation.ToBaseRelativePath(navigation.Uri).Split('?', '#')[0]);
        if (stranger && (AnonymousReadRoutes.IsSharePage(path) || PublicWallRedirect.TryLiveWall(path, out _)))
        {
            mark.Mark();
        }
        else
        {
            mark.Clear();
        }
    }
}
