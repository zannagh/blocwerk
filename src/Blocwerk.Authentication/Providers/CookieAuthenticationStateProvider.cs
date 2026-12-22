using System.Security.Claims;
using Blocwerk.Authentication.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Authentication.Providers;

public class CookieAuthenticationStateProvider : AuthenticationStateProvider
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private AuthenticationState? _cachedState;
    private bool _isInitialized;

    public CookieAuthenticationStateProvider(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    /// <summary>
    /// Adopts a principal that was signed in during the CURRENT request, so the rest of that request
    /// resolves as the new identity.
    /// </summary>
    /// <remarks>
    /// <c>SignInAsync</c> only writes a Set-Cookie header; it does not retroactively change
    /// <c>HttpContext.User</c>, and this provider resolves from the request it can see — the
    /// unauthenticated one that arrived. So without this call the rest of the request keeps
    /// resolving as whoever it was before the sign-in (anonymous, or the previous member), and a
    /// pending attempt would be attributed accordingly.
    /// <para>
    /// This makes the new principal explicit for the remainder of the request, and marks it as
    /// settled so no later resolve re-reads the stale request state. It is a within-request fix
    /// only: the next request carries the cookie and resolves normally. Only ever call it with a
    /// principal that has just been signed in on this same request.
    /// </para>
    /// </remarks>
    public void AdoptSignedInPrincipal(ClaimsPrincipal principal)
    {
        _cachedState = new AuthenticationState(principal);
        _isInitialized = true;
    }

    public override Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        if (_isInitialized && _cachedState != null)
        {
            return Task.FromResult(_cachedState);
        }

        var httpContext = _httpContextAccessor.HttpContext;

        // An API key is a machine credential that lives on a device bolted to a wall. It may never
        // establish a Blazor circuit: doing so would render every [Authorize] page as its owner.
        // The scheme selection already keeps API keys off page paths; this is the second lock.
        if (httpContext?.User.Identity?.IsAuthenticated == true && !httpContext.User.IsApiKeyPrincipal())
        {
            _cachedState = new AuthenticationState(httpContext.User);
            _isInitialized = true;
            return Task.FromResult(_cachedState);
        }

        // Nobody. The cookie itself is never read here: HttpContext.User already is the session it holds, and one the
        // cookie handler refused (an idle kiosk, a revoked key, a session ended elsewhere) must not come back to life.
        _cachedState = new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
        return Task.FromResult(_cachedState);
    }
}
