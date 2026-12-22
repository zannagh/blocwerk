using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.AppleSignIn;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Guards the bearer-header routing of the API key scheme and — most importantly — that the
/// principal it builds resolves back to the SAME user identifier, so CurrentUserService finds the
/// existing user instead of silently creating a duplicate.
/// </summary>
public sealed class ApiKeyAuthenticationHandlerTests : IDisposable
{
    private const string ValidToken = "bwk_" + "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private readonly SqliteConnection connection;
    private readonly TestDbContextFactory dbContextFactory;
    private readonly IApiKeyService apiKeyService = Substitute.For<IApiKeyService>();
    private readonly User user;

    public ApiKeyAuthenticationHandlerTests()
    {
        var connectionString = TestDbContextFactory.IsolatedDatabase();
        connection = new SqliteConnection(connectionString);
        connection.Open();
        dbContextFactory = new TestDbContextFactory(connectionString);

        user = new User { Identifier = "Some Climber__gh|4711", DisplayName = "Some Climber" };
        using var db = dbContextFactory.CreateDbContext();
        db.Database.EnsureCreated();
        db.Users.Add(user);
        db.SaveChanges();
    }

    [Fact]
    public async Task NoAuthorizationHeader_YieldsNoResult()
    {
        var result = await AuthenticateAsync(authorizationHeader: null);

        Assert.True(result.None);
    }

    [Fact]
    public async Task NonApiKeyBearer_YieldsNoResult()
    {
        var result = await AuthenticateAsync("Bearer eyJhbGciOiJIUzI1NiJ9.payload.signature");

        Assert.True(result.None);
        await apiKeyService.DidNotReceiveWithAnyArgs().FindActiveAsync(default!, default);
    }

    [Fact]
    public async Task UnknownOrRevokedToken_Fails()
    {
        apiKeyService.FindActiveAsync(ValidToken, Arg.Any<CancellationToken>()).Returns((ApiKey?)null);

        var result = await AuthenticateAsync($"Bearer {ValidToken}");

        Assert.False(result.Succeeded);
        Assert.False(result.None);
        Assert.NotNull(result.Failure);
    }

    [Fact]
    public async Task ValidWallKey_ProducesScopedPrincipalWithMatchingUserIdentifier()
    {
        var wallId = Guid.NewGuid();
        var key = new ApiKey
        {
            Name = "Sensor",
            Scope = ApiKeyScope.Wall,
            UserId = user.Id,
            WallId = wallId,
            KeyHash = "hash",
            Prefix = "bwk_0123",
        };
        apiKeyService.FindActiveAsync(ValidToken, Arg.Any<CancellationToken>()).Returns(key);

        var result = await AuthenticateAsync($"Bearer {ValidToken}");

        Assert.True(result.Succeeded);
        var principal = result.Principal!;
        var identity = Assert.IsType<ClaimsIdentity>(principal.Identity);

        Assert.Equal(ApiKeyAuthenticationHandler.SchemeName, identity.AuthenticationType);
        Assert.Equal(user.Identifier, identity.ToUserIdentifier());
        Assert.True(principal.IsApiKeyPrincipal());
        Assert.Equal(ApiKeyScope.Wall, principal.GetApiKeyScope());
        Assert.Equal(key.Id, principal.GetApiKeyId());
        Assert.Equal(wallId, principal.GetApiKeyWallId());
    }

    [Fact]
    public async Task ValidUserKey_CarriesUserScopeAndNoWallClaim()
    {
        var key = new ApiKey
        {
            Name = "Script",
            Scope = ApiKeyScope.User,
            UserId = user.Id,
            KeyHash = "hash",
            Prefix = "bwk_0123",
        };
        apiKeyService.FindActiveAsync(ValidToken, Arg.Any<CancellationToken>()).Returns(key);

        var result = await AuthenticateAsync($"Bearer {ValidToken}");

        Assert.True(result.Succeeded);
        var principal = result.Principal!;
        Assert.Equal(ApiKeyScope.User, principal.GetApiKeyScope());
        Assert.Null(principal.GetApiKeyWallId());
        Assert.Equal("User", principal.FindFirstValue(ApiKeyClaimTypes.Scope));
        Assert.Equal(user.Identifier, ((ClaimsIdentity)principal.Identity!).ToUserIdentifier());
    }

    [Fact]
    public async Task ValidInstallationKey_CarriesInstallationScopeAndNoWallClaim()
    {
        var key = new ApiKey
        {
            Name = "Deploy hook",
            Scope = ApiKeyScope.Installation,
            UserId = user.Id,
            KeyHash = "hash",
            Prefix = "bwk_0123",
        };
        apiKeyService.FindActiveAsync(ValidToken, Arg.Any<CancellationToken>()).Returns(key);

        var result = await AuthenticateAsync($"Bearer {ValidToken}");

        Assert.True(result.Succeeded);
        var principal = result.Principal!;

        // The scope claim is what the InstallationApiKey policy matches on, and there is no wall to
        // claim: this key belongs to the installation, not to a place in it.
        Assert.Equal(ApiKeyScope.Installation, principal.GetApiKeyScope());
        Assert.Equal("Installation", principal.FindFirstValue(ApiKeyClaimTypes.Scope));
        Assert.Null(principal.GetApiKeyWallId());
    }

    [Theory]
    [InlineData(ApiKeyScope.User, true, true)]
    [InlineData(ApiKeyScope.User, false, false)]
    [InlineData(ApiKeyScope.Wall, true, true)]
    [InlineData(ApiKeyScope.Wall, false, false)]
    [InlineData(ApiKeyScope.Kiosk, true, false)]
    [InlineData(ApiKeyScope.Installation, true, false)]
    public async Task WriteClaim_OnlyOnAPersonalOrWallKeyThatAllowsWrites(ApiKeyScope scope, bool allowWrite, bool expected)
    {
        var key = new ApiKey
        {
            Name = "Script",
            Scope = scope,
            UserId = user.Id,
            KeyHash = "hash",
            Prefix = "bwk_0123",
            AllowWrite = allowWrite,
        };
        apiKeyService.FindActiveAsync(ValidToken, Arg.Any<CancellationToken>()).Returns(key);

        var result = await AuthenticateAsync($"Bearer {ValidToken}");

        Assert.Equal(expected, result.Principal!.HasClaim(ApiKeyClaimTypes.AllowWrite, "true"));
        await apiKeyService.Received(1).MarkUsedAsync(key, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(ApiKeyScope.User, true, true)]
    [InlineData(ApiKeyScope.User, false, false)]
    [InlineData(ApiKeyScope.Wall, true, false)]
    [InlineData(ApiKeyScope.Kiosk, true, false)]
    [InlineData(ApiKeyScope.Installation, true, false)]
    public async Task LoggingClaim_OnlyOnAPersonalKeyThatAllowsIt(ApiKeyScope scope, bool allowLogging, bool expected)
    {
        var key = new ApiKey
        {
            Name = "Script",
            Scope = scope,
            UserId = user.Id,
            KeyHash = "hash",
            Prefix = "bwk_0123",
            AllowWrite = true,
            AllowLogging = allowLogging,
        };
        apiKeyService.FindActiveAsync(ValidToken, Arg.Any<CancellationToken>()).Returns(key);

        var result = await AuthenticateAsync($"Bearer {ValidToken}");

        Assert.Equal(expected, result.Principal!.MayLogClimbs());
        Assert.False(result.Principal!.IsDeviceKey());
    }

    [Theory]
    [InlineData(ApiKeyScope.User, true, true)]
    [InlineData(ApiKeyScope.User, false, false)]
    [InlineData(ApiKeyScope.Wall, true, false)]
    [InlineData(ApiKeyScope.Kiosk, true, false)]
    public async Task DeviceClaim_OnlyOnAPersonalKeyMadeByADeviceLink(ApiKeyScope scope, bool isDevice, bool expected)
    {
        var key = new ApiKey
        {
            Name = "iPhone: Test",
            Scope = scope,
            UserId = user.Id,
            KeyHash = "hash",
            Prefix = "bwk_0123",
            AllowWrite = true,
            IsDevice = isDevice,
        };
        apiKeyService.FindActiveAsync(ValidToken, Arg.Any<CancellationToken>()).Returns(key);

        var result = await AuthenticateAsync($"Bearer {ValidToken}");

        Assert.Equal(expected, result.Principal!.HasClaim(ApiKeyClaimTypes.Device, "true"));
        Assert.Equal(expected, result.Principal!.IsDeviceKey());
    }

    [Fact]
    public async Task AKeyOfAnErasedOwner_IsNotRecordedAsUsed()
    {
        var key = new ApiKey
        {
            Name = "Orphan",
            Scope = ApiKeyScope.User,
            UserId = Guid.NewGuid(),
            KeyHash = "hash",
            Prefix = "bwk_0123",
        };
        apiKeyService.FindActiveAsync(ValidToken, Arg.Any<CancellationToken>()).Returns(key);

        var result = await AuthenticateAsync($"Bearer {ValidToken}");

        Assert.False(result.Succeeded);
        await apiKeyService.DidNotReceiveWithAnyArgs().MarkUsedAsync(default!, default);
    }

    [Fact]
    public async Task AKeyOfASuspendedOwner_Fails_AndWorksAgainOnceUnsuspended()
    {
        var key = new ApiKey { Name = "iPhone", Scope = ApiKeyScope.User, UserId = user.Id, KeyHash = "hash", Prefix = "bwk_0123", IsDevice = true };
        apiKeyService.FindActiveAsync(ValidToken, Arg.Any<CancellationToken>()).Returns(key);

        await SetSuspendedAsync(DateTimeOffset.UtcNow);
        Assert.False((await AuthenticateAsync($"Bearer {ValidToken}")).Succeeded);
        await apiKeyService.DidNotReceiveWithAnyArgs().MarkUsedAsync(default!, default);

        await SetSuspendedAsync(null);
        Assert.True((await AuthenticateAsync($"Bearer {ValidToken}")).Succeeded);
    }

    [Fact]
    public async Task ARealDeviceKeyPrincipal_MayPatchThePublicSharingSwitch_ItIsNotAnApiKeySession()
    {
        var key = new ApiKey { Name = "iPhone", Scope = ApiKeyScope.User, UserId = user.Id, KeyHash = "hash", Prefix = "bwk_0123", IsDevice = true };
        apiKeyService.FindActiveAsync(ValidToken, Arg.Any<CancellationToken>()).Returns(key);
        var authenticated = await AuthenticateAsync($"Bearer {ValidToken}");
        Assert.True(authenticated.Succeeded);
        var http = new DefaultHttpContext { User = authenticated.Principal! };

        // A key resolves to its owner only on a route that opted into authorization, as /api/v1/me/profile does.
        http.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new AuthorizeAttribute()), "profile"));
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(http);
        var session = new ApiKeySessionContext(accessor);
        var currentUser = new CurrentUserService(
            new BlocwerkSettings(),
            dbContextFactory,
            Substitute.For<IPasswordLoginService>(),
            Substitute.For<ITotpService>(),
            authenticationStateProvider: null,
            accessor: accessor,
            apiKeySession: session);
        var controller = new MeProfileController(currentUser, Substitute.For<IAppleSignInService>())
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };

        var result = await controller.Patch(JsonDocument.Parse("""{ "sharesInfoOnPublicWalls": true }""").RootElement.Clone());

        Assert.True(authenticated.Principal!.IsDeviceKey());
        Assert.False(session.IsApiKeySession);
        Assert.True(Assert.IsType<MeProfileResponse>(Assert.IsType<OkObjectResult>(result).Value).SharesInfoOnPublicWalls);
        await using var db = dbContextFactory.CreateDbContext();
        Assert.True((await db.Users.FindAsync(user.Id))!.SharesInfoOnPublicWalls);
    }

    [Fact]
    public async Task ChallengeWritesPlain401()
    {
        var context = new DefaultHttpContext();
        var handler = await CreateHandlerAsync(context);

        await handler.ChallengeAsync(properties: null);

        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
        Assert.False(context.Response.Headers.ContainsKey("Location"));
    }

    public void Dispose() => connection.Dispose();

    private async Task SetSuspendedAsync(DateTimeOffset? at)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var row = await db.Users.FindAsync(user.Id);
        row!.SuspendedAt = at;
        await db.SaveChangesAsync();
    }

    private async Task<AuthenticateResult> AuthenticateAsync(string? authorizationHeader)
    {
        var context = new DefaultHttpContext();
        if (authorizationHeader is not null)
        {
            context.Request.Headers.Authorization = authorizationHeader;
        }

        var handler = await CreateHandlerAsync(context);
        return await handler.AuthenticateAsync();
    }

    private async Task<ApiKeyAuthenticationHandler> CreateHandlerAsync(HttpContext context)
    {
        var options = Substitute.For<IOptionsMonitor<ApiKeyAuthenticationOptions>>();
        options.Get(Arg.Any<string>()).Returns(new ApiKeyAuthenticationOptions());

        var handler = new ApiKeyAuthenticationHandler(
            options,
            NullLoggerFactory.Instance,
            UrlEncoder.Default,
            apiKeyService,
            dbContextFactory);

        var scheme = new AuthenticationScheme(
            ApiKeyAuthenticationHandler.SchemeName,
            ApiKeyAuthenticationHandler.SchemeName,
            typeof(ApiKeyAuthenticationHandler));

        await handler.InitializeAsync(scheme, context);
        return handler;
    }
}
