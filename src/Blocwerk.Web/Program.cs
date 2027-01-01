using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Reflection;
using Blocwerk.Authentication;
using Blocwerk.Authentication.Controllers;
using Blocwerk.Authentication.Endpoints;
using Blocwerk.Authentication.Services;
using Blocwerk.Core;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Recognition.Remote;
using Blocwerk.Core.Services;
using Blocwerk.Core.Telemetry;
using Blocwerk.HoldDetection;
using Blocwerk.Web.AppApi;
using Blocwerk.Web.Components;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.DeviceLinks;
using Blocwerk.Web.Endpoints;
using Blocwerk.Web.Endpoints.Feed;
using Blocwerk.Web.HealthChecks;
using Blocwerk.Web.Maintenance;
using Blocwerk.Web.Redaction;
using Blocwerk.Web.State;
using Blocwerk.Web.State.Feed;
using Blocwerk.Web.WallTraining;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Sinks.OpenTelemetry;

namespace Blocwerk.Web;

public static class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        var serviceName = "Blocwerk";
        var serviceVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0.1.0";
        var otlpEndpoint = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];

        var loggerConfiguration = new LoggerConfiguration()
            .Enrich.FromLogContext()

            // After every other enricher: link tokens and sign-in codes never reach a sink.
            .Enrich.With<SecretUrlLogEnricher>()

            // stdout only: docker captures it, and in production the host's log collector ships the container log to
            // Loki (Grafana), which keeps it across redeploys. No log files in the container or on the host.
            // Full date and level on every line, so a line read on its own (Loki, grep) is dated, and the collector can
            // join exception continuation lines to the line that starts with this prefix.
            .WriteTo.Console(new LogEntryFormatter());

        // Levels per category: defaults in LoggingLevels, overridable with Logging__LogLevel__<Category> (compose/env).
        // The framework categories stay at Warning so only genuine problems (and our own Information logs) ship; Debug
        // produced ~200k rows/day here, almost all EF Core connection/reader chatter and Kestrel keep-alive noise.
        LoggingLevels.Apply(loggerConfiguration, builder.Configuration);

        // Ship logs to the OTLP collector so they land next to traces and metrics (e.g. the
        // Aspire dashboard's Structured Logs view). Serilog is the one log pipeline here —
        // UseSerilog() routes every ILogger<T> through it — so exporting from the sink captures
        // both the framework/ILogger logs and the static Log.* calls in a single place. Without
        // this the OTLP endpoint saw no logs at all, because UseSerilog(writeToProviders: false)
        // detaches the Microsoft.Extensions.Logging providers.
        if (!string.IsNullOrEmpty(otlpEndpoint))
        {
            loggerConfiguration.WriteTo.OpenTelemetry(options =>
            {
                options.Endpoint = otlpEndpoint;
                options.Protocol = OtlpProtocol.Grpc;
                options.ResourceAttributes.Add("service.name", serviceName);
                options.ResourceAttributes.Add("service.version", serviceVersion);
            });
        }

        Log.Logger = loggerConfiguration.CreateLogger();

        builder.Host.UseSerilog();

        // Register the custom instruments (incl. observable gauges) before the meter is exported.
        BlocwerkMetrics.Initialize();

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName: serviceName, serviceVersion: serviceVersion))
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource(Otel.ActivitySource.Name)
                    .AddAspNetCoreInstrumentation(options =>
                    {
                        options.RecordException = true;
                        options.EnrichWithHttpRequest = (activity, httpRequest) =>
                        {
                            activity.SetTag("http.request.path", httpRequest.Path.Value);
                        };
                        options.EnrichWithHttpResponse = (activity, httpResponse) =>
                        {
                            activity.SetTag("http.response.status_code", httpResponse.StatusCode);
                        };
                    })
                    .AddHttpClientInstrumentation(options => { options.RecordException = true; })

                    // Before the exporter: link tokens and sign-in codes never leave with a trace.
                    .AddProcessor(new SecretUrlTraceProcessor());

                if (!string.IsNullOrEmpty(otlpEndpoint))
                {
                    tracing.AddOtlpExporter();
                }
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddMeter(Otel.Meter.Name)
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()

                    // Keeps the latest values in memory and serves them at /metrics for scraping,
                    // independent of whether an OTLP collector is configured (see MapPrometheusScrapingEndpoint).
                    .AddPrometheusExporter();

                if (!string.IsNullOrEmpty(otlpEndpoint))
                {
                    metrics.AddOtlpExporter();
                }
            });

        // Logs are exported to OTLP by the Serilog OpenTelemetry sink configured above, so no
        // separate Microsoft.Extensions.Logging OTLP provider is registered here.
        // Blocwerk:Server:TrustedProxies (empty = trust every sender, as before). See TrustedProxies.
        builder.Services.AddOptions<ForwardedHeadersOptions>()
            .Configure<Blocwerk.Core.Configuration.BlocwerkSettings>(
                (options, blocwerk) => TrustedProxies.Apply(options, blocwerk.Server.TrustedProxies));

        builder.ConfigureCoreServices(out var settings)
            .ConfigureAuthenticationAndAuthorization(settings)
            .ConfigureHoldDetection(settings.HoldDetection)
            .UseRecognitionMode();
        builder.Services.AddSingleton<Blocwerk.Core.Recognition.Pull.IPullDirectionModel, Blocwerk.Web.Recognition.OnnxPullDirectionModel>();
        builder.Services.AddSingleton<Blocwerk.Core.Recognition.Pull.PullProposer>();

        builder.Services.AddControllersWithViews(options => options.Filters.Add<LostFormPage>())
            .AddApplicationPart(typeof(AccountController).Assembly);

        // The OpenAPI description of the API-key surface (docs/openapi), served at /openapi/v1.json.
        builder.Services.AddBlocwerkOpenApi();

        builder.Services.AddRazorComponents()
            .AddInteractiveServerComponents(options =>
            {
                // Phones on gym wifi drop the websocket constantly. If the server discards the
                // circuit before the client reconnects, the reconnect is rejected and the user is
                // forced to reload (losing in-page state). The client retries for minutes
                // (see blazor-boot.js), so hold the disconnected circuit's state longer to match —
                // a walk-out-of-signal-and-back-in recovers in place instead of hitting "Reload".
                // Read from EditActivityPolicy, not written twice: the busy-lease TTL is DERIVED
                // from this period (a lease must outlive every window in which its circuit could
                // still resume in place), so the two numbers must not be able to drift.
                options.DisconnectedCircuitRetentionPeriod = EditActivityPolicy.DisconnectedCircuitRetention;
                options.DisconnectedCircuitMaxRetained = EditActivityPolicy.DisconnectedCircuitMaxRetained;
            })
            .AddHubOptions(o =>
            {
                // Blazor Server pushes JS interop return values through the SignalR
                // hub; the 32 KB default trips as soon as JS returns a PNG
                // or any other >32 KB payload. 64 MB is well above anything a
                // wall photo would produce.
                o.MaximumReceiveMessageSize = 64 * 1024 * 1024;

                // Tolerate briefly-quiet clients (backgrounded mobile tab, a network blip) before
                // tearing the circuit down: a dropped circuit is what flashes the "something went
                // wrong" UI. Server pings every 15s; a client has 60s (up from the 30s default) of
                // silence before it's considered gone.
                o.KeepAliveInterval = TimeSpan.FromSeconds(15);
                o.ClientTimeoutInterval = EditActivityPolicy.ClientTimeout;

                // Logging only: why a connection closed, and reconnects the server turned down.
                o.AddFilter<CircuitConnectionLogFilter>();

                // While the instance runs public walls, circuits callers with nothing start on the share pages are held
                // to a few per address, a bounded number in all and a start rate, so they cannot crowd out members'.
                o.AddFilter<Access.AnonymousCircuitCapFilter>();
            });

        builder.Services.AddRazorPages();
        builder.Services.AddServerSideBlazor();

        // The boulder create/revise pages read the experience cookie server-side on the initial
        // (prerender) load so the right experience renders with no client-side flash.
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSingleton<Blocwerk.Core.Public.IVisitorReadBudget, Endpoints.HttpVisitorReadBudget>();
        builder.Services.AddSingleton(sp => new Endpoints.PublicWallSet(
            Endpoints.PublicWallSet.DefaultRefresh, sp.GetService<ILogger<Endpoints.PublicWallSet>>()));
        builder.Services.AddSingleton<Endpoints.GuestWalls>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<Endpoints.GuestWalls>());
        builder.Services.AddSingleton(new Access.AnonymousCircuitCaps());
        builder.Services.AddSingleton(new Access.PublicPageBucket());
        builder.Services.AddScoped<Access.CircuitGuestReadBudget>();
        builder.Services.AddScoped<Blocwerk.Core.Public.IGuestReadBudget>(sp => sp.GetRequiredService<Access.CircuitGuestReadBudget>());
        builder.Services.AddScoped<CircuitHandler>(sp => sp.GetRequiredService<Access.CircuitGuestReadBudget>());
        builder.Services.AddSingleton(new Access.CodeEntryBucket());
        builder.Services.AddScoped<Access.CircuitCodeEntryBudget>();
        builder.Services.AddScoped<CircuitHandler>(sp => sp.GetRequiredService<Access.CircuitCodeEntryBudget>());
        builder.Services.AddSingleton(new Access.SignupCodeBuckets());
        builder.Services.AddScoped<Access.CircuitSignupCodeLimit>();
        builder.Services.AddScoped<Blocwerk.Core.Abstractions.ISignupCodeLimit>(sp => sp.GetRequiredService<Access.CircuitSignupCodeLimit>());
        builder.Services.AddScoped<CircuitHandler>(sp => sp.GetRequiredService<Access.CircuitSignupCodeLimit>());

        // Per-circuit cache of the user's live session, so the tab bar and the activity page share
        // one source of truth and the "Session" indicator lights up the moment a session starts.
        builder.Services.AddScoped<SessionState>();
        builder.Services.AddScoped<PastGymDay>();
        builder.Services.AddScoped<SessionBrowse>();
        builder.Services.AddSingleton(new AttentionCountCache());
        builder.Services.AddScoped<AttentionCountState>();
        builder.Services.AddScoped<Components.Pages.Attention.AttentionAnswering>();

        // Per-circuit cache of wall/boulder aggregate reads, so revisits are served from memory and edits
        // live-refresh. Invalidated by the live feed: synchronously by this process's own commits
        // (FeedCommits), and scoped per event through the circuit's hub subscriptions.
        builder.Services.AddScoped<ICircuitFeedViewer, CircuitFeedViewer>();
        builder.Services.AddScoped<WallFeedLink>();
        builder.Services.AddScoped<WallCacheState>();
        builder.Services.AddScoped<CircuitPresence>();
        builder.Services.AddScoped<CircuitHandler, CircuitPresenceHandler>();
        builder.Services.AddScoped<WallStandings>();
        builder.Services.AddScoped<WallPageMemory>();
        builder.Services.AddScoped<BoulderPageTurn>();

        // Per-circuit answer to "may this session drive the global keyboard shortcuts?". Scoped so
        // the kiosk wall's opt-in flag is read once per circuit, whichever component asks first.
        builder.Services.AddScoped<KeyboardShortcutGate>();

        // The change-journal audit of the automation API's writes (panel update, wall preparation).
        builder.Services.AddScoped<ApiWriteAudit>();

        // The companion app's code exchange (POST /api/device-link/token) is rate limited per client address.
        builder.Services.AddDeviceLinkRateLimit();

        // Sign in with Apple: per-address limits on the anonymous routes, a server-wide nonce cap and the nonce signer.
        builder.Services.AddAppleSignInWeb();

        // The app's username and password sign-in: per-address and per-login limits, and the DeviceSignIn setting.
        builder.Services.AddDevicePasswordSignIn(builder.Configuration);

        // Counts live circuits into the "connected users" gauge.
        builder.Services.AddScoped<CircuitHandler, TelemetryCircuitHandler>();

        // Opened / connection up / down / closed per circuit at Information, with the client class and durations.
        builder.Services.AddScoped<CircuitHandler, CircuitLifecycleLogHandler>();

        // Primes IKioskContext at circuit start, while the connection's HttpContext is still on the
        // stack, so the kiosk device cookie is captured once and held for the circuit's life.
        builder.Services.AddScoped<CircuitHandler, KioskCircuitHandler>();

        // Wall Training without an account: the guest cookie and the limit on their uploads.
        builder.Services.AddTrainingGuests();
        builder.Services.AddScoped<OwnSignOut>();
        builder.Services.AddScoped<CircuitHandler, BrowserSessionCircuitHandler>();
        builder.Services.AddScoped<CircuitHandler, Access.AnonymousCircuitHandler>();
        builder.Services.AddSingleton<Blocwerk.Core.Public.IVisitKeys, Access.DataProtectedVisitKeys>();
        builder.Services.AddSingleton<Blocwerk.Core.Public.VisitHandles>();

        // A 3D view session's circuit hosts the 3D page and the layout's islands only (View3DComponentActivator), and its
        // grant (member on the wall, device key live) is checked again every minute (View3DCircuitWatchdog).
        builder.Services.AddScoped<Microsoft.AspNetCore.Components.IComponentActivator, View3DComponentActivator>();
        builder.Services.AddScoped<CircuitHandler, View3DCircuitWatchdog>();

        // In-memory brute-force throttle for kiosk registration and kiosk PIN attempts. Singleton so
        // it spans circuits and requests; deliberately not the user-row login lockout (see the type).
        builder.Services.AddSingleton<KioskThrottleRegistry>();

        // Device pairings in flight: the tablet's circuit, the approving admin's circuit and the
        // completion HTTP request are three different scopes that must see the same entry, so this
        // is a singleton for the same reason the throttle is. Entries live three minutes and losing
        // them on restart costs a re-tap of "get a new code".
        builder.Services.AddSingleton<KioskPairingRegistry>();

        // Re-detect plans made over the device API: run in the background (at most two detector runs at once) and kept
        // until their apply (the web keeps them in the page).
        builder.Services.AddSingleton(_ => new RedetectPlanStore());
        builder.Services.AddSingleton<IRedetectPlanner, ScopedRedetectPlanner>();
        builder.Services.AddSingleton(sp => new RedetectPlanRunner(
            sp.GetRequiredService<RedetectPlanStore>(), sp.GetRequiredService<IRedetectPlanner>(), sp.GetRequiredService<ILogger<RedetectPlanRunner>>(),
            ownRunnersOnly: sp.GetService<Blocwerk.Core.OwnRunners.OwnRunnersOnlyGate>() is { } gate ? gate.Applies : null));

        // The one routine both approval entry points go through. Scoped, because it resolves the
        // acting user from the ambient session rather than being handed a user id.
        builder.Services.AddScoped<KioskPairingApprover>();

        // Logs the ascent tapped on a kiosk boulder page before anybody was picked. Scoped: it
        // mutates the CURRENT request's principal so the attempt resolves as the member who just
        // signed in.
        builder.Services.AddScoped<KioskPendingAttemptLogger>();

        // App-wide, in-memory "busy" signal: the singleton registry tracks unsaved in-flight edits
        // across every circuit; the scoped wrapper is injected into the editing components and
        // releases its leases on circuit teardown (backstop against an abrupt disconnect).
        builder.Services.AddSingleton<EditActivityRegistry>();
        builder.Services.AddScoped<CircuitEditActivity>();

        // When an open editor holds the deploy gate: recent real input, page not hidden for long, bounded hold.
        builder.Services.AddOptions<EditPresenceOptions>()
            .Bind(builder.Configuration.GetSection(EditPresenceOptions.SectionName))
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<EditPresenceOptions>, EditPresenceOptionsValidator>();

        // The pre-deploy flush: open editors register how to persist their unsaved state (scoped), and the
        // autodeploy hook's POST /api/v1/maintenance/flush-edits runs them all (singleton hub).
        builder.Services.AddSingleton<EditFlushHub>();
        builder.Services.AddScoped<CircuitEditFlush>();

        // Core's long-running work (capture video upload + frame extraction) holds the same gate.
        builder.Services.AddSingleton<IDeployBusyGate, EditActivityDeployBusyGate>();

        // Long background work says when it expects to be done (/health/busy-eta), so autodeploy can wait for it.
        builder.Services.AddSingleton<DeployBusyEtaBoard>();

        // "Blocwerk is updating soon": raised by the deploy while it waits for the busy gate (see UpdateSoonNotice).
        builder.Services.AddSingleton(sp => new UpdateSoonNotice(sp.GetService<TimeProvider>() ?? TimeProvider.System));

        // Heartbeats this circuit's leases while its connection is UP, so a lease whose client has
        // gone silent (a sleeping tablet behind a NAT) expires on its TTL instead of holding
        // /health/ready-to-deploy at 503 until the process restarts — which used to block the very
        // deploy that would have cleared it.
        builder.Services.AddScoped<CircuitHandler, EditActivityCircuitHandler>();

        // Admin-triggered maintenance. The runner is a singleton because a job outlives the circuit
        // that started it; it takes an EditActivityRegistry lease for its duration, so a run holds
        // /health/ready-to-deploy at 503 and the autodeploy hook waits instead of recreating the
        // container underneath it. Nothing here runs on its own — there is no hosted service.
        builder.Services.AddSingleton<MaintenanceJobRunner>();
        builder.Services.AddScoped<ImageVariantWarmer>();
        builder.Services.AddScoped<AvatarNormalizer>();

        // The 3D runners' rate limit. Registered through RateLimitPolicies like the API-key login's, so the
        // app keeps ONE OnRejected that dispatches per policy (a second AddRateLimiter would overwrite it).
        builder.Services.AddRunnerRateLimit();

        // The iPhone scan upload's per-user-and-key limit (see WallScanRateLimit): an endpoint filter after
        // authentication, not a RateLimitPolicies policy, since UseRateLimiter runs before authentication.
        builder.Services.AddWallScanRateLimit();

        // The device keys' per-key limit on the sync reads (documents, /a/, manifest); cookie callers are not counted.
        builder.Services.AddDeviceKeySyncRateLimit();

        // GET /api/v1/demo: the demo wall for an app with no account, limited per address like the sign-in routes.
        builder.Services.AddDemoRateLimit();
        builder.Services.AddPublicWallListRateLimit();
        builder.Services.AddAccessRequestRateLimit();
        builder.Services.AddScoped<Blocwerk.Web.Controllers.DeviceWallSettingsReader>();

        // The feed's catch-up and stream routes (PR 1.6): their open-stream caps and their per-address rate limit, also
        // through RateLimitPolicies.
        builder.Services.AddFeedStream();

        // Health checks: "busy" (Degraded while editing, not Unhealthy) gates deploys; "database"
        // probes PostgreSQL. Both are surfaced anonymously via MapHealthChecks below.
        builder.Services.AddHealthChecks()
            .AddCheck<BusyHealthCheck>("busy", tags: new[] { "busy" })
            .AddCheck<DatabaseHealthCheck>("database", tags: new[] { "db" });

        ConfigureApiCookieBehaviour(builder.Services);

        var app = builder.Build();

        app.UseForwardedHeaders();
        app.UseStagingHeaders(settings.Staging);
        app.UseSlowRequestLogging();

        // Outside the exception handler, so its bodiless 500 is covered too: a kiosk tablet never sits on a dead
        // error page. Kiosk navigations only — see the class docs.
        app.UseKioskErrorRecovery();

        // A cookie that no longer names anybody who may sign in must land on a sign-in prompt, not a
        // 500 the user cannot read their way out of. Narrow by design — see the class docs.
        app.UseUnresolvableSessionRedirect();

        app.Use(async (context, next) =>
        {
            var headers = context.Response.Headers;
            headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Content-Security-Policy"] =
                "default-src 'self'; " +
                "script-src 'self' 'unsafe-inline' 'unsafe-eval'; " +
                "style-src 'self' 'unsafe-inline'; " +
                "img-src 'self' data: blob:; " +

                // hls.js plays HLS through Media Source Extensions: the <video> src is a blob: URL for the
                // MediaSource (media-src blob:) and hls.js may run its demuxer in a blob-sourced web worker
                // (worker-src blob:, connect-src blob: for that worker's same-origin segment fetches).
                // Segments themselves are same-origin, already covered by 'self'. script-src is untouched.
                "media-src 'self' blob:; " +
                "connect-src 'self' blob: ws: wss:; " +
                "worker-src 'self' blob:; " +
                "font-src 'self'; " +
                "frame-ancestors 'none'";

            // The service worker is served from /js/ but must control the whole origin. A worker
            // may only claim a scope broader than its own path when the server opts in with this
            // header (see wwwroot/js/pwa.js).
            if (context.Request.Path.Equals("/js/service-worker.js", StringComparison.OrdinalIgnoreCase))
            {
                headers["Service-Worker-Allowed"] = "/";
            }

            await next();
        });

        // Before authentication: a client that is too old is told so, not that it is signed out.
        app.UseAppApiContract();

        app.MapStaticAssets();
        app.ConfigureCoreApplication();
        // Before authentication, so it runs after the cookie handler on the way out (see the method).
        app.UsePublicWallListWithoutCookies(app.Services.GetRequiredService<Blocwerk.Core.Access.PublicWallsSwitch>());
        // A signed-out read of a gym goes to its page for visitors, before authorization would ask for an account.
        app.ConfigureAuthenticationMiddlewares(b => b.UseMiddleware<Access.PublicGymRedirect>());

        // After authentication, so it sees who is asking: an anonymous read of a wall can't save anything.
        app.UseMiddleware<Access.AnonymousRequestMiddleware>();

        // A visit keeps a Wall Training guest; signing in moves the guest's photos to the account.
        app.UseMiddleware<TrainingGuestMiddleware>();

        // The remembered last page leaves a browser that is not (or no longer) signed in to its account.
        app.UseMiddleware<LastPageCookieMiddleware>();

        // Secondary wall pages keep the static fallback for signed-out visitors.
        app.UseMiddleware<Access.PublicWallRedirect>();

        // A load of a visitor's static page is counted per address before its queries run.
        app.UseMiddleware<Access.PublicPageReadLimit>();

        // After authorization, so it sees who is asking: a read-only guest's write routes end here.
        app.UseMiddleware<Access.GuestWriteMiddleware>();

        // WithStaticAssets: controller endpoints carry the fingerprinted asset map (ResourceAssetCollection), which the
        // signed-out page (SiteDataClearing.SignedOutPage) uses for its scripts, as BlocwerkApp does through @Assets.
        app.MapControllers().WithStaticAssets();
        app.MapBlocwerkOpenApi();
        app.MapAppApiInfo();

        // Personal-API-key browser login for automation. OFF by default: unmapped (a plain 404)
        // unless Blocwerk:Auth:ApiKeyLogin:Enabled is set. See ApiKeyLoginEndpoints.
        app.MapApiKeyLogin(settings);

        // The 3D runners' pull API (runner keys, never user sessions); rate-limited per caller.
        app.MapRunnerApi();

        // Prometheus/OpenMetrics scrape endpoint for the custom + runtime + ASP.NET metrics.
        // Handy for a quick `curl http://<host>:5050/metrics` when the dashboard isn't in reach.
        // It is unauthenticated and carries operational counts (no PII; wall ids are hashed), so
        // keep it off any public reverse-proxy route or scrape it only from the internal network.
        app.MapPrometheusScrapingEndpoint();

        // Full health report as JSON (overall status + each check's name/status/description/data,
        // so the "busy" entry is visible). Anonymous by default — there is no FallbackPolicy and
        // /health is not under /api, so the cookie handler never redirects it. DB-down => overall
        // Unhealthy => 503; busy (Degraded) keeps the overall report at 200.
        app.MapHealthChecks("/health", new HealthCheckOptions
        {
            ResponseWriter = HealthCheckResponseWriter.WriteAsync,
        });

        // Deploy gate: only the "busy" check, mapped so idle => 200 and busy => 503. The deploy
        // hook polls this and waits while it returns 503. The plain-text body is a stable token —
        // "idle" only when the busy check is Healthy, "busy" otherwise — so the hook asserts on the
        // body, not just the 2xx, and a fail-open (a 200 that somehow isn't idle) can't slip past.
        app.MapHealthChecks("/health/ready-to-deploy", new HealthCheckOptions
        {
            Predicate = r => r.Tags.Contains("busy"),
            ResultStatusCodes =
            {
                [HealthStatus.Healthy] = StatusCodes.Status200OK,
                [HealthStatus.Degraded] = StatusCodes.Status503ServiceUnavailable,
                [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
            },
            ResponseWriter = (context, report) =>
            {
                context.Response.ContentType = "text/plain";
                return context.Response.WriteAsync(report.Status == HealthStatus.Healthy ? "idle" : "busy");
            },
        });

        // Seconds until whatever holds the gate expects to let go (background work's ETA, or the cutoff of a present
        // editor); 0 when none. Plain text next to ready-to-deploy, whose "idle"/"busy" body stays exactly as the
        // deployed autodeploy hook reads it. See BusyEta.
        app.MapGet("/health/busy-eta", (DeployBusyEtaBoard board, EditActivityRegistry registry, IOptions<EditPresenceOptions> presence, [FromServices] UpdateSoonNotice updateSoon) =>
                Results.Text(BusyEta.SecondsLeft(board, registry, presence, updateSoon: updateSoon).ToString(System.Globalization.CultureInfo.InvariantCulture)))
            .AllowAnonymous();

        // Liveness beacon for the "server is updating" overlay: anonymous, no database, and it
        // carries the id of THIS process so a client can tell a dropped socket from a replaced
        // container. Mapped next to the health endpoints and outside /api for the same reason they
        // are — see AliveEndpoints.
        app.MapAlive();

        // The offline gym client under /v/ (Blocwerk.Client, Phase 3). This also installs the middleware that redirects
        // /v and wrong-case /V/… to /v/; the shell itself is OfflineClientShellController, its files are static assets.
        app.MapOfflineClient();

        app.MapRazorComponents<BlocwerkApp>()
            .AddInteractiveServerRenderMode();

        // The wall photo routes (current, per generation, staged). They sit under /api/walls, so
        // they are covered by WallPhotoEndpointAuthorizationTests.
        app.MapWallPhotos();

        // Per-panel photos for big (multi-image) walls; same browser-only auth posture as the
        // wall photo routes above.
        app.MapWallPanelPhotos();

        // The hybrid zoom's close-ups of a zoomed panel view (experimental, 404 unless HybridZoom:Enabled); same posture.
        app.MapWallPanelCloseUp();

        // Per-facet textures of a solved glyph wall model (3D view); same posture as the panel photos.
        app.MapWallGeometryTextures();

        // The photo-real (Gaussian splat) scene of the same model; same posture as its textures.
        app.MapWallGeometrySplats();
        app.MapWallGeometryMeshes();

        // Content-addressed wall assets (/api/walls/{w}/a/{sha}), revalidated (no-cache); same posture as the wall media above.
        app.MapAssets();
        app.MapVisitorAvatars();
        app.MapVisitorContent();

        // A new visit for an app that reads a public wall with no account.
        app.MapPublicVisit();
        app.MapVisitorWall();

        // A gym's sections, boulders and map for an app with no account.
        app.MapPublicGyms(app.Services.GetRequiredService<Blocwerk.Core.Access.PublicWallsSwitch>());

        // The working-data documents beside them (/api/walls/{w}/d/view3d/{sha}, design §6.5); same posture.
        app.MapWallDocuments();

        // The demo wall's 3D view and leaderboard for a share link (/api/walls/{w}/view3d, /leaderboard); the demo only.
        app.MapShareWallReads();

        // Their manifest per wall and the device's cache partition (design §6.4, §6.6).
        app.MapAssetManifest();

        // The signed-in reader's own ticks and favourites of a wall (/api/me/walls/{w}/mine), for the offline client.
        app.MapMine();

        // The live feed over HTTP: a wall's catch-up pages and event stream, and the caller's own rows (/api/me/changes).
        app.MapFeed();

        // Device reports of the photo-real view (start, level steps, lost contexts), logged only.
        app.MapPhotoRealDiagnostics();

        // The on-device storage probe's progress beacons (/storage-probe), logged only.
        app.MapStorageProbe();

        // User avatar bytes; same browser-only auth posture as the wall photo routes above.
        app.MapUserAvatars();
        app.MapHoldProductImages();
        app.MapHoldModels();

        // Beta clips and their poster frames (see BetaVideoFileEndpoints).
        app.MapBetaVideoFiles();

        app.MapBetaVideoUpload();

        // Wall Training's photo upload and previews (see WallTrainingEndpoints).
        app.MapWallTraining();

        // The picture a gym's map is traced from, for the gym's people (see GymPlanPictureEndpoints).
        app.MapGymPlanPictures();

        // An earlier photo of any wall, for the administration page that removes one (see EarlierPhotoAdministrationEndpoint).
        app.MapEarlierPhotoAdministration();

        // The app admin's demo routes: make, refresh and look over a demo wall (see DemoAdminEndpoints).
        app.MapDemoAdmin();

        // The list of public walls: no route at all unless the instance runs public walls.
        app.MapPublicWallList(app.Services.GetRequiredService<Blocwerk.Core.Access.PublicWallsSwitch>());

        // Request Access: a signed-in person asks to join a public wall, and its admins decide. Answers 404 with the switch off.
        app.MapWallAccessRequests();

        // A capture draft's optional walk-along video (photo-real view only), streamed to disk.
        app.MapCaptureVideoUpload();

        // A capture photo for the "Make sizes exact" picker (wall admin only, see CapturePhotoEndpoint).
        app.MapCapturePhotos();

        // The "Update panels + 3D" drop zone: one photo or video per request (see WallRefreshUploadEndpoint).
        app.MapWallRefreshUpload();

        // The companion app's iPhone scan upload: begin, one file per PUT, commit (see WallScanEndpoints).
        app.MapWallScans();
        app.MapWallScanProcessing();

        // The scan imagery behind the photo viewer, members only (see ScanViewEndpoint).
        app.MapScanView();

        // The pictures of the confirm screen's cards, made on request (see WallRefreshCheckCropEndpoint).
        app.MapWallRefreshCheckCrops();
        app.MapWallRefreshReviewCrops();
        app.MapWallLookOverCrops();

        // HLS adaptive-bitrate ladder for a Ready clip that has one. Same wall/share-token gate as the
        // byte route above (see BetaVideoHlsEndpoints); a denial or an MP4-only clip is a 404 and the
        // player falls back to the byte route.
        app.MapBetaVideoHls();

        // Gallery item bytes for the signed-in browser (uploads, the wall photo, retired
        // generation photos). Lives outside /api because /api is the API-key surface.
        app.MapWallGalleryImages();

        // DEVELOPMENT-ONLY: an unauthenticated HTTP harness that drives and visualises the whole
        // big-wall update (stage photos → run the OpenCV/YOLO carryover matcher → promote / discard)
        // over the API, so the matcher can be iterated on without the Blazor UI. The mutating routes
        // impersonate the wall's owner so the real service's wall-admin guard still passes.
        if (app.Environment.IsDevelopment())
        {
            app.MapDevWallUpdate();

            // DEVELOPMENT-ONLY: sign-in shortcut so Playwright can authenticate as an existing wall
            // owner without real credentials, issuing the same auth cookie as a normal login. Never
            // mapped outside Development. See DevAuthEndpoints.
            app.MapDevAuth();

            // DEVELOPMENT-ONLY: change-journal revert / export / replay admin harness. Never mapped
            // outside Development; each handler re-checks the environment. See ChangeJournalDevEndpoints.
            app.MapDevJournal();

            // DEVELOPMENT-ONLY, experimental: scan pipeline import and wall model export seed. See DevScanImportEndpoints.
            app.MapDevScanImport();
        }

        app.Run();
    }

    /// <summary>
    /// Two adjustments the offline queue depends on, applied after
    /// <c>ConfigureAuthenticationAndAuthorization</c> has registered the cookie handler.
    /// <list type="number">
    /// <item>Pin the auth cookie to <c>SameSite=Lax</c>. This is already the framework default,
    /// but the offline endpoints lean on it as half of their CSRF defence (see
    /// <see cref="RequireClientHeaderAttribute"/>), so it is stated rather than inherited.</item>
    /// <item>Answer <c>401</c> instead of redirecting to the login page for <c>/api</c> requests.
    /// Without this a queued replay made after the session expired would follow the 302, receive
    /// the login page with status 200, and the queue would wrongly treat the action as applied
    /// and drop it.</item>
    /// </list>
    /// </summary>
    internal static void ConfigureApiCookieBehaviour(IServiceCollection services)
    {
        services.PostConfigure<CookieAuthenticationOptions>(
            CookieAuthenticationDefaults.AuthenticationScheme,
            options =>
            {
                options.Cookie.SameSite = SameSiteMode.Lax;

                var redirectToLogin = options.Events.OnRedirectToLogin;
                options.Events.OnRedirectToLogin = context =>
                {
                    // The feed routes answer with their own refusal body, so an offline client reads one shape (PR 1.6).
                    if (FeedEndpoints.IsFeedPath(context.Request.Path))
                    {
                        return FeedRequestAccess.WriteChallengeAsync(context.Response);
                    }

                    if (IsApiRequest(context.Request))
                    {
                        // With the reason (SignOutReasons): a u- device locks its data on `expired` and wipes it otherwise.
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        SignOutReason.Stamp(context.HttpContext);
                        return Task.CompletedTask;
                    }

                    // "Create an account" in the app: the sign-up first, back to the device link after it.
                    if (DeviceLinkSignupRedirect.SignupLocation(context.Request) is { } signup)
                    {
                        context.Response.Redirect(signup);
                        return Task.CompletedTask;
                    }

                    return redirectToLogin(context);
                };

                var redirectToAccessDenied = options.Events.OnRedirectToAccessDenied;
                options.Events.OnRedirectToAccessDenied = context =>
                {
                    if (IsApiRequest(context.Request))
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        return Task.CompletedTask;
                    }

                    return redirectToAccessDenied(context);
                };
            });
    }

    private static bool IsApiRequest(HttpRequest request)
    {
        return request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase);
    }
}
