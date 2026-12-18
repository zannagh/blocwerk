// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// The pipeline tests' authentication: a request carrying <see cref="Header"/> is a signed-in browser user (a cookie
/// identity, not a key; with a user id as the header's value, that user's) or, by the header's value, a wall key, a
/// personal key or a linked device key; any other request is nobody. A challenge answers 401 and a forbid 403, as the app's schemes do
/// for an API caller.
/// </summary>
internal sealed class HeaderSignInHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <summary>The scheme's name.</summary>
    public const string Scheme = "TestCookies";

    /// <summary>The header that signs a request in.</summary>
    public const string Header = "X-Test-Signed-In";

    /// <inheritdoc />
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.ContainsKey(Header))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        // "wall" and "personal" are API-key principals, as the key scheme makes them; anything else is a browser user.
        // A user id is that user's browser session (the "uid" claim a password sign-in carries); "sliding" is a browser
        // session whose cookie is renewed on this request; anything else is a browser user with no id in its claims.
        var who = Request.Headers[Header].ToString();
        if (who == "sliding")
        {
            Response.Cookies.Append("session", "renewed");
        }

        var principal = who switch
        {
            "wall" => DeviceKeyTestPrincipals.Wall(),
            "personal" => DeviceKeyTestPrincipals.Plain(),
            "device" => DeviceKeyTestPrincipals.Device(),
            _ when Guid.TryParse(who, out var uid) => new ClaimsPrincipal(
                new ClaimsIdentity([new Claim(ClaimTypes.Name, "x"), new Claim("uid", uid.ToString())], "Cookies")),
            _ => new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "x")], "Cookies")),
        };
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme)));
    }
}
