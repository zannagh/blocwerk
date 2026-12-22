using System.Text;
using Blocwerk.Authentication.Apple;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Endpoints;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Authentication.Kiosk;
using Blocwerk.Authentication.Middleware;
using Blocwerk.Authentication.Providers;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets.Partition;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.TopLogger;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace Blocwerk.Authentication;

public static class AuthenticationServices
{
    /// <summary>
    /// Request header carrying the antiforgery request token for JSON callers (the offline queue).
    /// Shared with the client in <c>offline-transport.js</c>.
    /// </summary>
    public const string AntiforgeryHeaderName = "X-Blocwerk-Antiforgery";

    /// <summary>The friendly page (Blocwerk.Web's AccessDenied) a forbidden signed-in human lands on.</summary>
    public const string AccessDeniedPath = "/access-denied";

    public static IHostApplicationBuilder ConfigureAuthenticationAndAuthorization(this IHostApplicationBuilder app, BlocwerkSettings configuration)
    {
        app.Services.AddHttpClient();
        app.Services.AddHttpContextAccessor();
        app.Services.AddAuthenticationCore();
        app.Services.AddCascadingAuthenticationState();
        var dataProtection = app.Services.AddDataProtection().SetApplicationName("Blocwerk");
        if (!app.Environment.IsDevelopment())
        {
            // Persist the key ring to a mounted volume (docker-compose maps ./dpkeys -> /app/keys).
            // Without this the keys live in the container's ephemeral filesystem and are regenerated
            // on every redeploy, which invalidates every auth cookie AND the OAuth state/correlation
            // cookie: everyone is logged out on each deploy, and anyone mid-login when a deploy lands
            // hits "auth_failed". In Development we keep the default local key store.
            dataProtection.PersistKeysToFileSystem(new System.IO.DirectoryInfo("/app/keys"));
        }

        app.Services.AddSingleton<RedirectUriProvider>();
        app.Services.AddSingleton<CodeBasedAuthProvider>();
        app.Services.AddSingleton<OAuth.OAuthCodeExchange>();
        app.Services.AddSingleton<LogoutTicket>();

        // Web Sign in with Apple; off (button hidden, routes fall back) until the APPLE_SIGNIN_* variables are set.
        app.AddAppleWebSignIn();
        app.Services.AddSingleton<ISecurityTokenHandler, JwtTokenHandler>();
        app.Services.AddSingleton<IRefreshTokenHandler, RefreshTokenHandler>();

        app.Services.AddScoped<AuthenticationStateProvider, CookieAuthenticationStateProvider>();
        app.Services.AddScoped<ICurrentUserService, CurrentUserService>();

        // Kiosk mode. The device cookie's protector is a singleton (it is stateless and reads the
        // same persisted key ring as the auth cookie); the context and the key validator are scoped,
        // because "is this session a kiosk" is a property of the request/circuit and both cache
        // within it. See KioskContext for how the scoped instance survives a live circuit.
        app.Services.AddSingleton<KioskDeviceCookie>();

        // A one-time visitor link's grant: read into the same scoped KioskContext, which makes the visitor the
        // other anonymous viewer of one wall (KioskViewing).
        app.Services.AddSingleton<VisitGrantCookie>();

        // The app's 3D view token (View3D/View3DSessionToken): its own Data Protection purpose, stateless like the cookie.
        app.Services.AddSingleton<View3D.View3DSessionToken>();
        app.Services.AddSingleton<View3D.View3DGrantCookie>();
        app.Services.AddScoped<IKioskContext, KioskContext>();
        app.Services.AddScoped<KioskKeyValidator>();
        app.Services.AddScoped<IDeviceKeyValidator, DeviceKeys.DeviceKeyValidator>();

        // The same scoped instance behind the Core-facing interface, so a Core service that must
        // GRANT on a kiosk registration (BoulderService's anonymous create) re-checks the key
        // through exactly the code path the kiosk endpoints do — including its 15-second
        // positive-only cache — rather than growing a second, drift-prone copy of the query.
        app.Services.AddScoped<IKioskKeyValidator>(sp => sp.GetRequiredService<KioskKeyValidator>());
        app.Services.AddScoped<IAuthorizationHandler, KioskRouteHandler>();

        // TOTP second factor: stateless, so a singleton. Uses the persisted DataProtection key ring to
        // encrypt the shared secret at rest (see the "blocwerk.totp" protector inside TotpService).
        app.Services.AddSingleton<ITotpService, TotpService>();

        // The password sign-in's checks (lookup, timing equaliser, lockout, code), shared by the web form and the app.
        app.Services.AddScoped<PasswordCredentialCheck>();

        // The asset-cache partition labels' HMAC key (design §6.6): its own secret, protected with the same key ring and
        // kept beside it on the persisted volume. Development keeps it in memory (labels change with each restart).
        var partitionKeyFile = app.Configuration["CachePartition:KeyFile"]
            ?? (app.Environment.IsDevelopment() ? null : "/app/keys/blocwerk-cache-partition.key");
        app.Services.AddSingleton<ICachePartitionKey>(sp => new DataProtectionCachePartitionKey(
            sp.GetRequiredService<IDataProtectionProvider>(),
            partitionKeyFile,
            sp.GetRequiredService<ILogger<DataProtectionCachePartitionKey>>()));

        // Step-up re-authentication before an irreversible account action. The ticket store and the
        // failure throttle are SINGLETONS: a ticket is issued in the OAuth callback's request scope
        // and spent later from a Blazor circuit, and a failure counter that reset with the circuit
        // would cap nothing.
        app.Services.AddSingleton<IAccountReauthTicketStore, AccountReauthTicketStore>();
        app.Services.AddSingleton<AccountReauthThrottle>();
        app.Services.AddScoped<IAccountReauthService, AccountReauthService>();
        app.Services.AddSingleton<IAuthorizationHandler, WallGalleryImageHandler>();

        // App-wide admin gate. Scoped, not singleton, because it resolves the current user through the
        // scoped ICurrentUserService — the Admin role is not a claim, so it must be read per request.
        app.Services.AddScoped<IAuthorizationHandler, AppAdminHandler>();

        // TopLogger token pair, encrypted at rest with the persisted DataProtection key ring
        // (protector "blocwerk.toplogger"). Lives here — with the DataProtection stack — while
        // Blocwerk.Core owns only the ITopLoggerTokenStore interface, so there is no circular reference.
        app.Services.AddScoped<ITopLoggerTokenStore, DataProtectionTopLoggerTokenStore>();

        // Personal-API-key browser login: its validator and rate-limit policy. Registered always so
        // the pipeline shape does not depend on configuration; the route itself is only mapped when
        // Blocwerk:Auth:ApiKeyLogin:Enabled is set (see ApiKeyLoginEndpoints).
        app.Services.AddApiKeyLogin();

        var policyScheme = "BlocwerkPolicy";

        app.Services.AddAuthentication(policyScheme)
            .AddPolicyScheme(policyScheme, policyScheme, options =>
            {
                // This policy scheme is the app's DEFAULT scheme, so whatever it forwards to
                // populates HttpContext.User on EVERY request. The selection — including the path
                // gate that keeps an API key off the browser's surface — lives in ApiKeySurface.
                options.ForwardDefaultSelector = ApiKeySurface.SelectScheme;
            })
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    LogValidationExceptions = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration.JwtKey)),
                    ValidateIssuer = true,
                    ValidIssuer = configuration.Server.JwtIssuer,
                    ValidateAudience = false,
                };
            })
            .AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, options =>
            {
                options.LoginPath = "/account/login";
                options.LogoutPath = "/account/logout";

                // A signed-in user an [Authorize] endpoint forbids (a non-admin on /administration).
                // Left unset this is the framework's /Account/AccessDenied, which nothing serves.
                options.AccessDeniedPath = AccessDeniedPath;
                options.SlidingExpiration = true;
                options.ExpireTimeSpan = TimeSpan.FromHours(8);

                // Kiosk sessions only: a 30-minute IDLE window, plus a re-check that the kiosk key
                // and the member's consent are both still live. Every principal without a kiosk
                // claim leaves the validator untouched on its first line, so the 8h sliding window,
                // the claims and the cookie of an ordinary login are exactly as they were.
                KioskSessionValidator.Configure(options);

                // A sign-in drops the sticky `forced`/`gone` marker of an earlier sign-out (the device's 401 lock).
                SignOutReason.Configure(options);
            })
            .AddScheme<ApiKeyAuthenticationOptions, ApiKeyAuthenticationHandler>(
                ApiKeyAuthenticationHandler.SchemeName,
                _ => { });

        app.Services.AddAuthorization(AddBlocwerkPolicies);

        app.Services.AddAntiforgery(options =>
        {
            // The offline queue posts JSON, not forms, so it has no field to put the token in and
            // sends this header instead. Setting HeaderName only ADDS the header as a source: a
            // request with a form content type and no header still falls back to the form field, so
            // every Blazor form keeps validating exactly as before.
            options.HeaderName = AntiforgeryHeaderName;

            options.Cookie.SecurePolicy = app.Environment.IsDevelopment()
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
        });

        return app;
    }

    /// <summary>
    /// The app's default and named authorization policies. Public so a test can evaluate a route's real policy
    /// (the write-route walk with a share token) without starting the host.
    /// </summary>
    /// <param name="options">The authorization options to fill.</param>
    public static void AddBlocwerkPolicies(AuthorizationOptions options)
    {
        // A bare [Authorize] must never be satisfiable by an API-key principal. That is done
        // by the assertion inside BuildHumanPolicy, NOT by naming schemes on the policy: a
        // policy that names schemes also challenges every one of them, so a signed-out human
        // got the JWT handler's bare 401 instead of the cookie handler's redirect to the
        // login page. See BuildHumanPolicy for the full reasoning.
        options.DefaultPolicy = BuildHumanPolicy(new AuthorizationPolicyBuilder());

        // No FallbackPolicy on purpose: it would apply to every endpoint without authorization
        // metadata, which includes the login routes and the anonymous share-token routes.
        options.AddPolicy(BlocwerkPolicies.WallApiKey, policy => BuildApiKeyPolicy(policy, ApiKeyScope.Wall));
        options.AddPolicy(BlocwerkPolicies.UserApiKey, policy => BuildApiKeyPolicy(policy, ApiKeyScope.User));
        options.AddPolicy(BlocwerkPolicies.AnyApiKey, policy => BuildApiKeyPolicy(policy, null));
        options.AddPolicy(
            BlocwerkPolicies.InstallationApiKey,
            policy => BuildApiKeyPolicy(policy, ApiKeyScope.Installation));
        options.AddPolicy(BlocwerkPolicies.HumanOrUserApiKey, HumanOrPersonalApiKeyPolicy.Build(new AuthorizationPolicyBuilder()));
        options.AddPolicy(BlocwerkPolicies.WallGalleryImage, BuildGalleryImagePolicy(new AuthorizationPolicyBuilder()));
        options.AddPolicy(BlocwerkPolicies.WallSync, DeviceKeyPolicies.BuildWallSync(new AuthorizationPolicyBuilder()));
        options.AddPolicy(BlocwerkPolicies.PublicRead, DeviceKeyPolicies.BuildPublicRead(new AuthorizationPolicyBuilder()));
        options.AddPolicy(BlocwerkPolicies.DeviceApiKey, DeviceKeyPolicies.BuildDeviceApiKey(new AuthorizationPolicyBuilder()));
        options.AddPolicy(BlocwerkPolicies.LoggingApiKey, DeviceKeyPolicies.BuildLoggingApiKey(new AuthorizationPolicyBuilder()));
        options.AddPolicy(BlocwerkPolicies.AppAdmin, BuildAppAdminPolicy(new AuthorizationPolicyBuilder()));
    }

    public static WebApplication ConfigureAuthenticationMiddlewares(this WebApplication app)
    {
        // Before authentication, so a throttled sign-in attempt costs no database lookup. Only endpoints
        // that opt in with RequireRateLimiting are limited; there is no global limiter.
        app.UseRateLimiter();
        app.UseAuthentication();

        // Development uses the REAL OAuth flow by default (the GitHub app allows
        // http://localhost:5050/oauth-callback). The dev auto-login bypass only kicks in when you
        // opt into it by setting BLOCWERK_DEV_USER to the identifier you want to act as.
        if (app.Environment.IsDevelopment()
            && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("BLOCWERK_DEV_USER")))
        {
            app.UseMiddleware<DevAuthenticationMiddleware>();
        }

        // After authentication — including the dev shim above, so it sees the final principal — and
        // before authorization, so a blocked path never reaches an endpoint. Also primes
        // IKioskContext for the request.
        app.UseMiddleware<KioskRestrictionMiddleware>();

        // The app's 3D view: redeem a one-time token into the blocwerk-view3d cookie, which KioskContext honours only on
        // its wall's 3D paths (View3DViewerPaths).
        app.UseMiddleware<View3D.View3DSessionRedeemMiddleware>();

        app.UseAuthorization();
        app.UseAntiforgery();
        return app;
    }

    /// <summary>
    /// A signed-in human: cookie for the Blazor app, JWT for the token callers. The API key is
    /// excluded by the assertion, not by a scheme list.
    /// </summary>
    /// <remarks>
    /// Deliberately names NO authentication schemes. A policy that names schemes challenges all of
    /// them on failure, so a signed-out visitor to an [Authorize] Blazor page got the JWT handler's
    /// bare 401 rather than the cookie handler's 302 to /account/login. With no schemes named,
    /// both authentication and challenge run through the app's default "BlocwerkPolicy" forwarder,
    /// which redirects — and nothing is lost on the security side: <see cref="ApiKeySurface"/>
    /// only forwards a <c>bwk_</c> bearer to the API-key scheme under /api/walls and /api/v1, so
    /// on any other path an API-key principal never exists in the first place, and where one does
    /// exist the assertion below rejects it. The assertion also covers the case where the policy
    /// is evaluated against a principal handed in directly — Blazor's AuthorizeRouteView does
    /// exactly that, and no scheme re-authentication happens there.
    /// </remarks>
    public static AuthorizationPolicy BuildHumanPolicy(AuthorizationPolicyBuilder policy)
    {
        return policy
            .RequireAuthenticatedUser()
            .RequireAssertion(context => !context.User.IsApiKeyPrincipal())

            // Satisfied immediately for every session that is not a kiosk. For a kiosk it is what
            // stops in-circuit navigation to pages outside the kiosk allow-list, which no middleware sees.
            .AddRequirements(new KioskRouteRequirement())
            .Build();
    }

    /// <summary>
    /// App-wide administration: authority over every wall and every user in the installation, which
    /// is not wall authority and is therefore never something a kiosk session inherits.
    /// </summary>
    /// <remarks>
    /// The <see cref="KioskRouteRequirement"/> here is load-bearing, not decoration. A NAMED policy
    /// REPLACES the default policy for the endpoints that reference it rather than adding to it, so
    /// the copy of this requirement in <see cref="BuildHumanPolicy"/> never runs for the
    /// administration dashboard — it carries <c>[Authorize(Policy = AppAdmin)]</c>. Without this
    /// line the "second layer" the kiosk page list claims to provide was dead code, and the
    /// middleware's path block was the only thing in the way.
    /// </remarks>
    public static AuthorizationPolicy BuildAppAdminPolicy(AuthorizationPolicyBuilder policy)
    {
        return policy
            .RequireAuthenticatedUser()
            .AddRequirements(new AppAdminRequirement())
            .AddRequirements(new KioskRouteRequirement())
            .Build();
    }

    /// <summary>
    /// The gallery byte route is reachable two ways: a signed-in human, or an anonymous viewer
    /// holding a wall's share token (validated by the endpoint itself). A machine caller has its
    /// own guarded route under /api and is rejected here, so a leaked wall key cannot walk the
    /// galleries of every other wall its owner belongs to.
    /// </summary>
    /// <remarks>
    /// Names no schemes, for the same reason as <see cref="BuildHumanPolicy"/>: an anonymous
    /// viewer arriving without a share token must be redirected to the login page, and a policy
    /// that names schemes would challenge the JWT handler too and answer with a bare 401. The
    /// API-key rejection lives in <see cref="WallGalleryImageHandler"/>, not in a scheme list.
    /// </remarks>
    public static AuthorizationPolicy BuildGalleryImagePolicy(AuthorizationPolicyBuilder policy)
    {
        return policy
            .AddRequirements(new WallGalleryImageRequirement())
            .Build();
    }

    /// <summary>
    /// Builds the policy for one API-key scope, or — with <paramref name="scope"/> null — the
    /// "any ordinary key" policy, which spans Wall and User and deliberately neither Kiosk nor
    /// Installation. Public so the privilege-boundary tests can assert that no scope satisfies
    /// another's policy, exactly as <see cref="BuildHumanPolicy"/> is.
    /// </summary>
    public static AuthorizationPolicy BuildApiKeyPolicy(AuthorizationPolicyBuilder policy, ApiKeyScope? scope)
    {
        policy.AddAuthenticationSchemes(ApiKeyAuthenticationHandler.SchemeName);
        policy.RequireAuthenticatedUser();
        string[] allowedScopes = scope is null
            ? [ApiKeyScope.Wall.ToString(), ApiKeyScope.User.ToString()]
            : [scope.Value.ToString()];
        policy.RequireClaim(ApiKeyClaimTypes.Scope, allowedScopes);
        return policy.Build();
    }
}
