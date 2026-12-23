using Blocwerk.Authentication.Providers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Blocwerk.Authentication.Controllers;

public partial class AccountController : Controller
{
    // Records the provider a returning visitor asked us to remember, so /account/login can re-auth
    // silently instead of showing the selection page again.
    private const string RememberedMethodCookie = Services.BrowserSessionValidator.RememberedMethodCookie;

    private readonly BlocwerkSettings _configuration;
    private readonly RedirectUriProvider _redirectUriProvider;
    private readonly OAuth.OAuthCodeExchange _codeExchange;
    private readonly ICurrentUserService _currentUserService;
    private readonly IDbContextFactory<BlocwerkDbContext> _dbContextFactory;
    private readonly IAccountMergeService _mergeService;
    private readonly IKioskContext _kioskContext;
    private readonly IDataProtector _linkProtector;
    private readonly IDataProtector _totpPendingProtector;
    private readonly IDataProtector _reauthProtector;
    private readonly Services.IAccountReauthTicketStore _reauthTicketStore;
    private readonly OAuth.OAuthRoundTripCookie _roundTripCookie;
    private readonly Services.LogoutTicket _logoutTicket;
    private readonly Apple.AppleWebSignIn _apple;
    private readonly Services.PasswordCredentialCheck _credentials;

    public AccountController(
        BlocwerkSettings settings,
        RedirectUriProvider redirectUriProvider,
        OAuth.OAuthCodeExchange codeExchange,
        ICurrentUserService currentUserService,
        IDbContextFactory<BlocwerkDbContext> dbContextFactory,
        IAccountMergeService mergeService,
        IPasswordLoginService passwordLoginService,
        IPasswordService passwordService,
        ILoginLockoutService loginLockout,
        Services.ITotpService totpService,
        IKioskContext kioskContext,
        Services.IAccountReauthTicketStore reauthTicketStore,
        IDataProtectionProvider dataProtectionProvider,
        Apple.AppleWebSignIn apple,
        Services.SecondFactorMail secondFactorMail)
    {
        _configuration = settings;
        _redirectUriProvider = redirectUriProvider;
        _codeExchange = codeExchange;
        _currentUserService = currentUserService;
        _dbContextFactory = dbContextFactory;
        _mergeService = mergeService;
        _kioskContext = kioskContext;
        _reauthTicketStore = reauthTicketStore;
        _apple = apple;
        _credentials = new Services.PasswordCredentialCheck(
            passwordLoginService,
            passwordService,
            loginLockout,
            totpService,
            dbContextFactory,
            secondFactorMail);
        _linkProtector = dataProtectionProvider.CreateProtector(LinkIntentPurpose);
        _totpPendingProtector = dataProtectionProvider.CreateProtector(Services.TotpPendingCookie.Purpose);
        _reauthProtector = dataProtectionProvider.CreateProtector(ReauthIntentPurpose);
        _roundTripCookie = new OAuth.OAuthRoundTripCookie(dataProtectionProvider);
        _logoutTicket = new Services.LogoutTicket(dataProtectionProvider);
    }

    private string BaseUrl => $"{Request.Scheme}://{Request.Host}";

    [HttpGet("/account/login")]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null, string? error = null, string? keep = null)
    {
        // Only carry a local returnUrl. A crafted absolute/cross-site value can't cause an open
        // redirect (LocalRedirect guards the return leg), but dropping it here fails fast and keeps a
        // bad value from riding through the whole flow only to bounce to an error page at the end.
        if (!string.IsNullOrEmpty(returnUrl) && !Url.IsLocalUrl(returnUrl))
        {
            returnUrl = null;
        }

        if (!string.IsNullOrEmpty(returnUrl))
        {
            TempData["ReturnUrl"] = returnUrl;
        }

        // A failed login returns here with ?error — always fall back to the selection page in that
        // case so silent re-auth can never spin into a redirect loop.
        if (!string.IsNullOrEmpty(error))
        {
            return Redirect(BuildOAuthSelectUrl(returnUrl, error, keep != "0"));
        }

        // Silent re-auth: if the visitor previously chose "remember my sign-in method" and that
        // provider is still enabled, challenge it straight away and skip the selection page. Not in the request
        // whose session was just refused: the provider would sign the browser in again without a click.
        if (!Services.SignOutReason.WasRefused(HttpContext)
            && Services.SessionRenewal.AwaitedOf(HttpContext) is null
            && Request.Cookies.TryGetValue(RememberedMethodCookie, out var remembered)
            && !string.IsNullOrEmpty(remembered)
            && GetProviderAuthConfig(remembered) is not null)
        {
            var target = $"/account/external?provider={Uri.EscapeDataString(remembered)}";
            if (!string.IsNullOrEmpty(returnUrl))
            {
                target += $"&returnUrl={Uri.EscapeDataString(returnUrl)}";
            }

            return RedirectLocalOr(target);
        }

        // Carry returnUrl to the selection page so the provider buttons preserve it too — the click
        // path then matches the silent path instead of relying on TempData alone.
        return Redirect(BuildOAuthSelectUrl(returnUrl, error: null, keepSignedIn: keep != "0"));
    }

    [HttpGet("/account/callback")]
    [AllowAnonymous]
    public async Task<IActionResult> Callback([FromQuery] string code, [FromQuery] string state)
    {
        if (string.IsNullOrEmpty(code))
        {
            // The user cancelled or denied at the provider (no code returned) — route through the
            // normal error path rather than dead-ending on a bare 400.
            // Taking the round trip spends its cookie and tells whether the sign-in form's box was ticked. Without the
            // cookie (the provider step took longer than it lives) nobody knows, so the box comes back unticked.
            var cancelled = _roundTripCookie.Take(Request, Response, state);
            return Redirect(LoginFailure("cancelled", cancelled?.Persistent ?? false));
        }

        // Only the browser that started this round trip may complete it. Everything below — step-up,
        // link and sign-in — runs for a round trip this browser holds the cookie for, and trades the
        // code with the provider that round trip went to.
        var roundTrip = TakeRoundTrip(state);
        if (roundTrip is null)
        {
            // The cookie is gone or expired, and the box's state with it: unticked, never a longer session than asked for.
            return Redirect(LoginFailure("auth_failed", persistent: false));
        }

        // An Apple round trip completes through the Apple link model rather than through UserIdentities: its sign-in,
        // link and step-up resolve the verified Apple ID, never an e-mail.
        if (roundTrip.Provider == Apple.AppleWebSettings.Provider)
        {
            return await HandleAppleCallbackAsync(code, state, roundTrip);
        }

        // A signed-in user re-proving themselves carries a step-up intent cookie BOUND TO THIS
        // CALLBACK'S STATE. Like the link branch below it never signs anybody in — it only answers
        // "is this identity yours" and hands the waiting page a single-use ticket. The state binding
        // is what keeps an abandoned step-up from swallowing an unrelated callback; without it any
        // account-link started in another tab came back as a step-up mismatch and was lost.
        if (TryReadReauthIntent(state, out var reauthUserId))
        {
            return await HandleReauthCallbackAsync(code, state, reauthUserId, roundTrip.Provider);
        }

        // A signed-in user attaching a provider carries a link-intent cookie bound to this round trip's
        // state: branch into linking BEFORE any sign-in so the normal login path stays entirely
        // unchanged for everyone else.
        if (TryReadLinkIntent(state, out var linkUserId, out var linkProvider))
        {
            return await HandleLinkCallbackAsync(code, state, linkUserId, linkProvider, roundTrip.Provider);
        }

        return await SignInWithProviderCodeAsync(code, state, roundTrip.Provider, roundTrip.Persistent);
    }

    // Builds the provider authorize URL (client_id + state + our /oauth-callback redirect, plus the
    // provider-specific response_type/scope). Shared by the login and account-link entry points.
    private string? BuildProviderAuthorizeUrl(string provider, string state)
    {
        var config = GetProviderAuthConfig(provider);
        if (config is null)
        {
            return null;
        }

        var parameters = new Dictionary<string, string>
        {
            ["client_id"] = config.Value.ClientId,
            ["state"] = state,
            ["redirect_uri"] = $"{BaseUrl}/oauth-callback",
        };

        if (provider == Apple.AppleWebSettings.Provider)
        {
            parameters["redirect_uri"] = AppleRedirectUri;
            if (HttpContext.Items[AppleNonceItem] is not string { Length: > 0 } rawNonce)
            {
                return null;
            }

            foreach (var (key, value) in Apple.AppleWebSignIn.AuthorizeParameters(rawNonce))
            {
                parameters[key] = value;
            }
        }
        else if (provider == "google")
        {
            parameters["response_type"] = "code";
            parameters["scope"] = "https://www.googleapis.com/auth/userinfo.email https://www.googleapis.com/auth/userinfo.profile";
        }
        else if (provider == "microsoft")
        {
            parameters["response_type"] = "code";
            parameters["scope"] = "User.Read";
        }

        var queryString = string.Join("&", parameters.Select(kvp =>
            $"{Uri.EscapeDataString(kvp.Key)}={Uri.EscapeDataString(kvp.Value)}"));

        return $"{config.Value.AuthUrl}?{queryString}";
    }

    /// <summary>
    /// The sign-in page's failure address for <paramref name="error"/>. An unticked "Keep me signed in" rides along as
    /// the plain flag <c>keep=0</c>, which only leaves the box unticked on the page: it never sets a cookie. A round
    /// trip started by the silent re-auth was not started from the form, but a remembered method means the box was ticked.
    /// </summary>
    private string LoginFailure(string error, bool persistent) =>
        persistent || Request.Cookies.ContainsKey(RememberedMethodCookie)
            ? $"/account/login?error={error}"
            : $"/account/login?error={error}&keep=0";

    private static string BuildOAuthSelectUrl(string? returnUrl, string? error, bool keepSignedIn = true)
    {
        var query = new List<string>();
        if (!string.IsNullOrEmpty(error))
        {
            query.Add($"error={Uri.EscapeDataString(error)}");
        }

        if (!string.IsNullOrEmpty(returnUrl))
        {
            query.Add($"returnUrl={Uri.EscapeDataString(returnUrl)}");
        }

        if (!keepSignedIn)
        {
            query.Add("keep=0");
        }

        return query.Count == 0 ? "/oauth-select" : $"/oauth-select?{string.Join("&", query)}";
    }

    private CookieOptions RememberedMethodCookieOptions() => new()
    {
        HttpOnly = true,
        Secure = Request.IsHttps,
        SameSite = SameSiteMode.Lax,
        IsEssential = true,
        MaxAge = TimeSpan.FromDays(365),
        Path = "/",
    };

    private (string AuthUrl, string ClientId)? GetProviderAuthConfig(string provider) => provider switch
    {
        "github" when _configuration.GitHubOAuth.Enabled => (_configuration.GitHubOAuth.OAuthUrl, _configuration.GitHubOAuth.ClientId),
        "microsoft" when _configuration.MicrosoftOAuth.Enabled => (_configuration.MicrosoftOAuth.OAuthUrl, _configuration.MicrosoftOAuth.ClientId),
        "google" when _configuration.GoogleOAuth.Enabled => (_configuration.GoogleOAuth.OAuthUrl, _configuration.GoogleOAuth.ClientId),
        Apple.AppleWebSettings.Provider when _apple.IsEnabled => (_apple.AuthorizeUrl, _apple.ServicesId),
        _ => null,
    };
}
