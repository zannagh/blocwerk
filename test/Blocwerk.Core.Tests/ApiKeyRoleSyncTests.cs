using System.Security.Claims;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The configured admin identifiers decide the app-wide admin bit when the owner signs in themselves. A request made
/// with one of their API keys must never promote or demote them.
/// </summary>
public class ApiKeyRoleSyncTests
{
    private const string Identifier = "Some Climber__gh|4711";

    [Theory]
    [InlineData(IdentityRole.Admin, false)]
    [InlineData(IdentityRole.User, true)]
    public async Task AnApiKeyRequest_NeverChangesTheOwnersRole(IdentityRole role, bool configuredAdmin)
    {
        using var h = new WallTestHarness();
        var owner = await SeedOwnerAsync(h, role);

        await Resolve(h, configuredAdmin, Principal(ApiKeyAuthenticationHandler.SchemeName));

        Assert.Equal(role, await RoleOfAsync(h, owner));
    }

    [Theory]
    [InlineData(IdentityRole.Admin, false)]
    [InlineData(IdentityRole.User, true)]
    public async Task ASessionSignedInWithAnApiKey_NeverChangesTheOwnersRole(IdentityRole role, bool configuredAdmin)
    {
        using var h = new WallTestHarness();
        var owner = await SeedOwnerAsync(h, role);

        await Resolve(h, configuredAdmin, Principal(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new Claim(ApiKeySessionClaims.AuthenticationMethod, ApiKeySessionClaims.ApiKeyMethod)));

        Assert.Equal(role, await RoleOfAsync(h, owner));
    }

    [Theory]
    [InlineData(IdentityRole.Admin, false, IdentityRole.User)]
    [InlineData(IdentityRole.User, true, IdentityRole.Admin)]
    public async Task ABrowserSignIn_StillSyncsTheRole(IdentityRole role, bool configuredAdmin, IdentityRole expected)
    {
        using var h = new WallTestHarness();
        var owner = await SeedOwnerAsync(h, role);

        await Resolve(h, configuredAdmin, Principal(CookieAuthenticationDefaults.AuthenticationScheme));

        Assert.Equal(expected, await RoleOfAsync(h, owner));
    }

    private static async Task<Guid> SeedOwnerAsync(WallTestHarness h, IdentityRole role)
    {
        await h.SeedWallAsync(holdCount: 0);
        var owner = new User { Identifier = Identifier, DisplayName = "Some Climber", Role = role };
        await using var db = h.CreateContext();
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        return owner.Id;
    }

    private static async Task<IdentityRole> RoleOfAsync(WallTestHarness h, Guid userId)
    {
        await using var db = h.CreateContext();
        return (await db.Users.SingleAsync(u => u.Id == userId)).Role;
    }

    private static async Task Resolve(WallTestHarness h, bool configuredAdmin, ClaimsPrincipal principal)
    {
        var settings = new BlocwerkSettings();
        if (configuredAdmin)
        {
            settings.AdminIdentifiers.Add(Identifier);
        }

        // An endpoint that declared authorization, as every route that accepts a key does.
        var context = new DefaultHttpContext { User = principal };
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(new AuthorizeAttribute()), "test"));
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(context);
        var service = new CurrentUserService(
            settings,
            h.DbContextFactory,
            Substitute.For<Abstractions.IPasswordLoginService>(),
            Substitute.For<ITotpService>(),
            authenticationStateProvider: null,
            accessor: accessor);

        await service.GetCurrentUserAsync();
    }

    private static ClaimsPrincipal Principal(string scheme, params Claim[] extra)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, "Some Climber"),
            new(ClaimTypes.NameIdentifier, "gh|4711"),
        };
        if (scheme == ApiKeyAuthenticationHandler.SchemeName)
        {
            claims.Add(new Claim(ApiKeyClaimTypes.Scope, nameof(ApiKeyScope.User)));
            claims.Add(new Claim(ApiKeyClaimTypes.ApiKeyId, Guid.NewGuid().ToString()));
        }

        claims.AddRange(extra);
        return new ClaimsPrincipal(new ClaimsIdentity(claims, scheme, ClaimTypes.Name, ClaimTypes.Role));
    }
}
