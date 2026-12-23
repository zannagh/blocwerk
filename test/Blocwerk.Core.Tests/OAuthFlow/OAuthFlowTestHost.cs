// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Apple;
using Blocwerk.Authentication.Controllers;
using Blocwerk.Authentication.Endpoints;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Authentication.OAuth;
using Blocwerk.Authentication.Providers;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.AppleSignIn;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Blocwerk.Web.DeviceLinks;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.OAuthFlow;

/// <summary>
/// The real <see cref="AccountController"/> and <see cref="AuthController"/> over an isolated SQLite database, with
/// GitHub, Google and Microsoft all enabled and stubbed by <see cref="StubOAuthProviders"/>. Forwarded headers are
/// believed from any sender, as in production with no trusted proxies configured.
/// </summary>
internal sealed class OAuthFlowTestHost : IAsyncDisposable
{
    public const string AntiforgeryPath = "/test/antiforgery";
    public const string WhoAmIPath = "/test/whoami";
    public const string LogoutTicketPath = "/test/logout-ticket";

    /// <summary>Ends every browser session of the caller, as the button on the profile does.</summary>
    public const string EndEverywherePath = "/test/end-everywhere";

    /// <summary>As <see cref="EndEverywherePath"/>, and answers with the path that keeps the caller's own browser signed in.</summary>
    public const string EndOthersPath = "/test/end-others";

    /// <summary>Tells the renewal that the caller's session is about to be renewed; answers with what takes that back.</summary>
    public const string AnnouncePath = "/test/announce-renewal";

    /// <summary>Takes one <see cref="AnnouncePath"/> back, by its answer.</summary>
    public const string WithdrawPath = "/test/withdraw-renewal";

    /// <summary>Whether the request is signed in, without ever loading the account.</summary>
    public const string HasSessionPath = "/test/has-session";

    /// <summary>The client secret every provider is configured with.</summary>
    public const string ClientSecret = "not-a-secret";

    private readonly SqliteConnection connection;
    private WebApplication app = null!;

    private OAuthFlowTestHost(SqliteConnection connection, TestDbContextFactory db)
    {
        this.connection = connection;
        Db = db;
    }

    public static Uri Origin { get; } = new("https://blocwerk.test/");

    public TestDbContextFactory Db { get; }

    public StubOAuthProviders Providers { get; } = new();

    public ManualClock Clock { get; } = new(DateTimeOffset.UtcNow);

    public IAccountMergeService Merges { get; } = Substitute.For<IAccountMergeService>();

    /// <summary>Knows no account; a password sign-in that gets as far as the check asks it for the name.</summary>
    public IPasswordLoginService PasswordLogins { get; } = Substitute.For<IPasswordLoginService>();

    /// <summary>The only way the app could make an HTTP call of its own; nothing in the sign-in path should.</summary>
    public IHttpClientFactory OutboundHttp { get; } = Substitute.For<IHttpClientFactory>();

    public static async Task<OAuthFlowTestHost> StartAsync()
    {
        var connectionString = TestDbContextFactory.IsolatedDatabase();
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        var db = new TestDbContextFactory(connectionString);
        await using (var context = db.CreateDbContext())
        {
            await context.Database.EnsureCreatedAsync();
        }

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        var host = new OAuthFlowTestHost(connection, db);
        host.app = host.Build(builder);
        await host.app.StartAsync();
        return host;
    }

    /// <summary>What an account's sessions are judged by; a real merge or suspension drops it.</summary>
    public IAccountSessionStates SessionStates => app.Services.GetRequiredService<IAccountSessionStates>();

    /// <summary>What the server protects its cookies with.</summary>
    public IDataProtectionProvider Protection => app.Services.GetRequiredService<IDataProtectionProvider>();

    public TestBrowser NewBrowser() => new(app.GetTestServer().CreateHandler(), Origin);

    public async ValueTask DisposeAsync()
    {
        await app.StopAsync();
        await app.DisposeAsync();
        await connection.DisposeAsync();
    }

    private static BlocwerkSettings Settings()
    {
        var values = new Dictionary<string, string?>
        {
            ["Blocwerk:Server:Url"] = Origin.ToString().TrimEnd('/'),
        };
        foreach (var name in new[] { "GitHub", "Google", "Microsoft" })
        {
            values[$"Blocwerk:{name}OAuth:Enabled"] = "true";
            values[$"Blocwerk:{name}OAuth:ClientId"] = $"{name}-client";
            values[$"Blocwerk:{name}OAuth:ClientSecret"] = ClientSecret;
        }

        return new BlocwerkSettings(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
    }

    private void AddServices(IServiceCollection services)
    {
        var settings = Settings();
        var kiosk = Substitute.For<IKioskContext>();
        services.AddSingleton(settings);
        services.AddSingleton<IDbContextFactory<BlocwerkDbContext>>(Db);
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddSingleton<RedirectUriProvider>();
        services.AddSingleton<CodeBasedAuthProvider>();
        services.AddSingleton<ISecurityTokenHandler>(Providers);
        services.AddSingleton(Merges);
        services.AddSingleton(kiosk);
        services.AddSingleton(PasswordLogins);
        services.AddWebPasswordSignInLimit();
        services.AddSingleton(Substitute.For<IPasswordService>());
        services.AddSingleton(Substitute.For<ILoginLockoutService>());
        services.AddSingleton(Substitute.For<ITotpService>());
        services.AddSingleton(Substitute.For<IEmailSender>());
        services.AddSingleton<SecondFactorMail>();
        services.AddSingleton<IAccountReauthTicketStore, AccountReauthTicketStore>();
        services.AddSingleton(OutboundHttp);
        services.AddSingleton<OAuthCodeExchange>();
        services.AddSingleton<LogoutTicket>();

        // Sign in with Apple as an installation without its settings has it: registered (see Build), and off.
        services.AddSingleton<IAppleNonceCodec>(new DataProtectionAppleNonceCodec(new EphemeralDataProtectionProvider()));
        services.AddSingleton(Substitute.For<IApiKeyService>());
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUserService>(sp => new CurrentUserService(
            settings,
            Db,
            sp.GetRequiredService<IPasswordLoginService>(),
            sp.GetRequiredService<ITotpService>(),
            accessor: sp.GetRequiredService<IHttpContextAccessor>(),
            kioskContext: kiosk));
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton<RootDbContextFactory>(new TestRootDbContextFactory(Db.ConnectionString));
        services.AddSingleton<IAccountSessionStates, AccountSessionStates>();
        services.AddSingleton<BrowserSessionCheck>();
        services.AddSingleton<SessionRenewal>();
        services.AddSingleton(Substitute.For<IApiKeySessionContext>());
        services.AddScoped<ISignOutEverywhereService, SignOutEverywhereService>();
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
        {
            BrowserSessionStart.Configure(options);
            BrowserSessionValidator.Configure(options);
            SignOutReason.Configure(options);
        });
        services.AddAuthorization();
        services.AddAntiforgery();
        services.AddControllersWithViews().ConfigureApplicationPartManager(parts =>
        {
            parts.ApplicationParts.Clear();
            parts.ApplicationParts.Add(new AssemblyPart(typeof(AccountController).Assembly));
        });

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
        });
    }

    private WebApplication Build(WebApplicationBuilder builder)
    {
        AddServices(builder.Services);
        builder.AddAppleSignIn();
        builder.AddAppleWebSignIn();

        var web = builder.Build();
        web.UseForwardedHeaders();
        web.UseRateLimiter();
        web.UseAuthentication();
        web.UseAuthorization();
        web.UseAntiforgery();
        web.MapControllers();
        web.MapGet(AntiforgeryPath, (IAntiforgery antiforgery, HttpContext http) =>
            $"token={antiforgery.GetAndStoreTokens(http).RequestToken}");
        web.MapGet(LogoutTicketPath, (LogoutTicket tickets, HttpContext http) => tickets.LogoutPathFor(http.User));
        web.MapGet(EndEverywherePath, (ISignOutEverywhereService sessions, HttpContext http) => sessions.EndAllAsync(http.RequestAborted));
        web.MapGet(AnnouncePath, (SessionRenewal renewal, HttpContext http) => renewal.Announce(http.User).ToString());
        web.MapGet(WithdrawPath, (SessionRenewal renewal, HttpContext http, Guid by) => renewal.Withdraw(SessionRenewal.AwaitedOf(http) ?? http.User, by));
        web.MapGet(EndOthersPath, async (
            ISignOutEverywhereService sessions, ICurrentUserService users, IAccountSessionStates states, SessionRenewal renewal, HttpContext http) =>
        {
            var me = (await users.GetCurrentUserAsync()).Id;
            await sessions.EndAllAsync(http.RequestAborted);
            return renewal.PathFor(http.User, me, (await states.OfAsync(me))!.SessionsEndedAt!.Value);
        });
        web.MapGet(HasSessionPath, (HttpContext http) => http.User.Identity?.IsAuthenticated == true ? "yes" : "no");
        web.MapGet(WhoAmIPath, async (ICurrentUserService users) =>
        {
            try
            {
                return (await users.GetCurrentUserAsync()).Id.ToString();
            }
            catch (UnauthorizedAccessException)
            {
                return "anonymous";
            }
        });
        return web;
    }
}
