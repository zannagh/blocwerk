// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Controllers;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Authentication.Providers;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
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
/// GitHub, Google and Microsoft all enabled and stubbed by <see cref="StubOAuthProviders"/>. The code exchange goes
/// through the real <c>/token</c> loopback; only the provider's own token endpoint is faked.
/// </summary>
internal sealed class OAuthFlowTestHost : IAsyncDisposable
{
    public const string AntiforgeryPath = "/test/antiforgery";
    public const string WhoAmIPath = "/test/whoami";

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

    public IAccountMergeService Merges { get; } = Substitute.For<IAccountMergeService>();

    /// <summary>When set, what the code exchange gets back instead of asking <c>/token</c>.</summary>
    public string? ForgedToken { get; set; }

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
            ["Blocwerk:JwtKey"] = "oauth-flow-tests-0123456789abcdef0123456789abcdef",
            ["Blocwerk:Server:Url"] = Origin.ToString().TrimEnd('/'),
        };
        foreach (var name in new[] { "GitHub", "Google", "Microsoft" })
        {
            values[$"Blocwerk:{name}OAuth:Enabled"] = "true";
            values[$"Blocwerk:{name}OAuth:ClientId"] = $"{name}-client";
            values[$"Blocwerk:{name}OAuth:ClientSecret"] = "not-a-secret";
        }

        return new BlocwerkSettings(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
    }

    private WebApplication Build(WebApplicationBuilder builder)
    {
        var settings = Settings();
        var kiosk = Substitute.For<IKioskContext>();
        var services = builder.Services;
        services.AddSingleton(settings);
        services.AddSingleton<IDbContextFactory<BlocwerkDbContext>>(Db);
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddSingleton<RedirectUriProvider>();
        services.AddSingleton<CodeBasedAuthProvider>();
        services.AddSingleton<ISecurityTokenHandler>(Providers);
        services.AddSingleton(Substitute.For<IRefreshTokenHandler>());
        services.AddSingleton(Merges);
        services.AddSingleton(kiosk);
        services.AddSingleton(Substitute.For<IPasswordLoginService>());
        services.AddSingleton(Substitute.For<IPasswordService>());
        services.AddSingleton(Substitute.For<ILoginLockoutService>());
        services.AddSingleton(Substitute.For<ITotpService>());
        services.AddSingleton<IAccountReauthTicketStore, AccountReauthTicketStore>();
        services.AddSingleton(sp => LoopbackClients(sp, this));
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUserService>(sp => new CurrentUserService(
            settings,
            Db,
            sp.GetRequiredService<IPasswordLoginService>(),
            sp.GetRequiredService<ITotpService>(),
            accessor: sp.GetRequiredService<IHttpContextAccessor>(),
            kioskContext: kiosk));
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie();
        services.AddAuthorization();
        services.AddAntiforgery();
        services.AddControllersWithViews().ConfigureApplicationPartManager(parts =>
        {
            parts.ApplicationParts.Clear();
            parts.ApplicationParts.Add(new AssemblyPart(typeof(AccountController).Assembly));
        });

        var web = builder.Build();
        web.UseAuthentication();
        web.UseAuthorization();
        web.UseAntiforgery();
        web.MapControllers();
        web.MapGet(AntiforgeryPath, (IAntiforgery antiforgery, HttpContext http) =>
            $"token={antiforgery.GetAndStoreTokens(http).RequestToken}");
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

    // The callback trades its code at this host's own /token, as in production; the loopback stays in memory.
    private static IHttpClientFactory LoopbackClients(IServiceProvider services, OAuthFlowTestHost host)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ =>
        {
            var server = (TestServer)services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>();
            return new HttpClient(new ForgingHandler(host, server.CreateHandler()));
        });
        return factory;
    }
}
