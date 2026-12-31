// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using System.Text.Encodings.Web;
using Blocwerk.Authentication.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>A signed-in browser, named by a header: a person's own sign-in, or one made with an API key.</summary>
internal sealed class BrowserSessionTestHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "browser";
    public const string Header = "X-Test-Session";
    public const string Person = "person";
    public const string ApiKeyLogin = "apikey";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var kind = Request.Headers[Header].ToString();
        if (kind.Length == 0)
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var identity = new ClaimsIdentity(SchemeName);
        if (kind == ApiKeyLogin)
        {
            identity.AddClaim(new Claim(ApiKeySessionClaims.AuthenticationMethod, ApiKeySessionClaims.ApiKeyMethod));
        }

        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}
