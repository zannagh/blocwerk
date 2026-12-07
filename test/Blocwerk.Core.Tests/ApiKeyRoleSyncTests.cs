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
/// with one of their API keys never promotes, keeps a configured admin's Admin, and still ends it once they are no
/// longer configured.
/// </summary>
public class ApiKeyRoleSyncTests
{
    private const string Identifier = "Some Climber__gh|4711";

    /// <summary>
    /// The configured entry carries the name the provider gave at sign-in; the identity rebuilt from a key carries the
    /// stored one. A configured admin must keep Admin through their keys either way.
    /// </summary>
    [Theory]
    [InlineData(true, Identifier)]
    [InlineData(true, "Renamed Since__gh|4711")]
    [InlineData(false, Identifier)]
    [InlineData(false, "Renamed Since__gh|4711")]
    public async Task AKeyRequest_OfAConfiguredAdmin_KeepsAdmin(bool keySession, string configured)
    {
        using var h = new WallTestHarness();
        var owner = await SeedOwnerAsync(h, IdentityRole.Admin);

        await Resolve(h, configured, KeyPrincipal(keySession));

        Assert.Equal(IdentityRole.Admin, await RoleOfAsync(h, owner));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AKeyRequest_OfAnAdminNoLongerConfigured_Demotes(bool keySession)
    {
        using var h = new WallTestHarness();
        var owner = await SeedOwnerAsync(h, IdentityRole.Admin);

        await Resolve(h, null, KeyPrincipal(keySession));

        Assert.Equal(IdentityRole.User, await RoleOfAsync(h, owner));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AKeyRequest_NeverPromotes(bool keySession)
    {
        using var h = new WallTestHarness();
        var owner = await SeedOwnerAsync(h, IdentityRole.User);

        await Resolve(h, Identifier, KeyPrincipal(keySession));

        Assert.Equal(IdentityRole.User, await RoleOfAsync(h, owner));
    }

    [Theory]
    [InlineData(IdentityRole.Admin, false, IdentityRole.User)]
    [InlineData(IdentityRole.User, true, IdentityRole.Admin)]
    public async Task ABrowserSignIn_StillSyncsTheRole(IdentityRole role, bool configuredAdmin, IdentityRole expected)
    {
        using var h = new WallTestHarness();
        var owner = await SeedOwnerAsync(h, role);

        await Resolve(h, configuredAdmin ? Identifier : null, Principal(CookieAuthenticationDefaults.AuthenticationScheme));

        Assert.Equal(expected, await RoleOfAsync(h, owner));
    }

    /// <summary>
    /// The configured entry may name a sign-in linked later. Entries carry no provider, so once another account holds the
    /// same subject (from another provider) it no longer says whose it is.
    /// </summary>
    [Theory]
    [InlineData(false, IdentityRole.Admin)]
    [InlineData(true, IdentityRole.User)]
    public async Task AKeyRequest_MatchesALinkedSignIn_UnlessAnotherAccountCarriesTheSubject(bool shared, IdentityRole expected)
    {
        using var h = new WallTestHarness();
        var owner = await SeedOwnerAsync(h, IdentityRole.Admin);
        await using (var db = h.CreateContext())
        {
            db.UserIdentities.Add(new UserIdentity { UserId = owner, Provider = "google", ProviderUserId = "g-99" });
            if (shared)
            {
                var other = new User { Identifier = "Someone Else__x", DisplayName = "Someone Else" };
                db.Users.Add(other);
                db.UserIdentities.Add(new UserIdentity { UserId = other.Id, Provider = "microsoft", ProviderUserId = "g-99" });
            }

            await db.SaveChangesAsync();
        }

        await Resolve(h, "Some Climber__g-99", KeyPrincipal(keySession: false));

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

    private static async Task Resolve(WallTestHarness h, string? configuredAdmin, ClaimsPrincipal principal)
    {
        var settings = new BlocwerkSettings();
        if (configuredAdmin is not null)
        {
            settings.AdminIdentifiers.Add(configuredAdmin);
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

    /// <summary>A bearer key, or a browser session that was signed in with a key.</summary>
    private static ClaimsPrincipal KeyPrincipal(bool keySession) => keySession
        ? Principal(CookieAuthenticationDefaults.AuthenticationScheme, new Claim(ApiKeySessionClaims.AuthenticationMethod, ApiKeySessionClaims.ApiKeyMethod))
        : Principal(ApiKeyAuthenticationHandler.SchemeName);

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
