// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Authentication.Services;

/// <summary>Scoped <see cref="ICallerSide"/>: read from the request's principal, inside a circuit from its authentication state.</summary>
/// <remarks>The state is read synchronously as in <see cref="ApiKeySessionContext"/>, under the same invariant.</remarks>
public sealed class CallerSide(IHttpContextAccessor httpContextAccessor, AuthenticationStateProvider? authenticationStateProvider = null) : ICallerSide
{
    /// <inheritdoc/>
    public SessionSide? Side
    {
        get
        {
            var principal = httpContextAccessor.HttpContext?.User;
            return Of(principal?.Identity is { IsAuthenticated: true } ? principal : CircuitPrincipal());
        }
    }

    /// <summary>The side a principal acts from.</summary>
    /// <param name="principal">The principal.</param>
    /// <returns>The side, or null when it is nobody's or a personal key's.</returns>
    public static SessionSide? Of(ClaimsPrincipal? principal)
    {
        if (principal?.Identity is not { IsAuthenticated: true })
        {
            return null;
        }

        if (principal.IsApiKeyPrincipal())
        {
            return principal.IsDeviceKey() ? SessionSide.App : null;
        }

        return ApiKeySessionClaims.IsApiKeySession(principal) ? null : SessionSide.Web;
    }

    private ClaimsPrincipal? CircuitPrincipal()
    {
        if (authenticationStateProvider is null)
        {
            return null;
        }

        var state = authenticationStateProvider.GetAuthenticationStateAsync();
        return state.IsCompletedSuccessfully ? state.Result.User : state.GetAwaiter().GetResult().User;
    }
}
