using Blocwerk.Authentication.Providers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Authentication.Controllers;

public class AuthController : ControllerBase
{
    private readonly RedirectUriProvider _redirectUriProvider;
    private readonly CodeBasedAuthProvider _codeBasedAuthProvider;

    public AuthController(
        RedirectUriProvider redirectUriProvider,
        CodeBasedAuthProvider codeBasedAuthProvider)
    {
        _redirectUriProvider = redirectUriProvider;
        _codeBasedAuthProvider = codeBasedAuthProvider;
    }

    [HttpGet("authorize")]
    [AllowAnonymous]
    public IActionResult Authorize([FromQuery] Dictionary<string, string>? inputQuery)
    {
        string queryString = string.Empty;
        if (inputQuery != null)
        {
            queryString = string.Join("&", inputQuery

                // ReSharper disable ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract - this can actually be null.
                .Where(k => k.Key != null && k.Value != null)
                .Select(kvp => $"{Uri.EscapeDataString(kvp.Key)}={Uri.EscapeDataString(kvp.Value)}"));
        }

        string redirectUri = string.IsNullOrEmpty(queryString)
            ? "/oauth-select"
            : $"/oauth-select?{queryString}";

        return LocalRedirect(redirectUri);
    }

    [HttpGet("/oauth-callback")]
    [AllowAnonymous]
    public IActionResult OAuthCallback(
        [FromQuery(Name = "state")] string state,
        [FromQuery(Name = "code")] string code)
    {
        if (string.IsNullOrEmpty(state))
        {
            return BadRequest("Missing state parameter.");
        }

        if (!_redirectUriProvider.GetRedirectUri(state, out var redirectUri))
        {
            return BadRequest("Unknown state parameter.");
        }

        if (string.IsNullOrEmpty(code))
        {
            return BadRequest("Missing code parameter.");
        }

        _codeBasedAuthProvider.AddCodeIdentityProvider(code, redirectUri.Provider, state);

        // Route through the static /signing-in spinner page rather than jumping straight to
        // /account/callback: the callback's token exchange takes ~1-2s, and the browser keeps the
        // spinner visible for that whole wait instead of showing a blank/tempting page. The page
        // forwards to /account/callback (a fixed local path — not taken from state, to avoid an
        // open redirect).
        return Redirect($"/signing-in?state={Uri.EscapeDataString(state)}&code={Uri.EscapeDataString(code)}");
    }
}
