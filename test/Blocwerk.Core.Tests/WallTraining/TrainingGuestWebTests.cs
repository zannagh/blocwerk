// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Reflection;
using System.Security.Claims;
using Blocwerk.Core.WallTraining;
using Blocwerk.Web.Controllers.WallTraining;
using Blocwerk.Web.WallTraining;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Where the guest cookie counts, and the limit on visitors' uploads.</summary>
public sealed class TrainingGuestWebTests
{
    private static readonly string Secret = TrainingGuests.NewSecret();

    [Theory]
    [InlineData("/wall-training")]
    [InlineData("/wall-training/3f2b")]
    [InlineData("/api/wall-training/projects")]
    [InlineData("/_blazor")]
    public void OnItsOwnRoutes_TheCookieCounts_ForNobodySignedIn(string path)
    {
        var visitor = Visitor(path);

        Assert.True(visitor.IsGuest);
        Assert.Equal(Secret, visitor.Secret);
    }

    [Fact]
    public void OnNoRouteOfTheAppOrTheApi_TheCookieCounts()
    {
        var routes = ControllerRoutes().ToList();
        Assert.Contains(routes, r => r.StartsWith("/api/v1/me/wall-training", StringComparison.Ordinal));

        var extra = new[] { "/api/wall-training/admin/export", "/api/wall-training", "/wall-trainings", "/administration/wall-training" };
        foreach (var path in routes.Concat(extra))
        {
            var visitor = Visitor(path);
            Assert.False(visitor.IsGuest, path);
            Assert.Null(visitor.Secret);
        }
    }

    [Fact]
    public void SignedIn_TheCookieCountsNowhere()
    {
        var visitor = Visitor("/wall-training", new ClaimsPrincipal(new ClaimsIdentity("test")));

        Assert.False(visitor.IsGuest);
        Assert.Null(visitor.Secret);
    }

    [Fact]
    public void ARequestWithAnAuthorizationHeader_IsNeverAGuests()
    {
        var visitor = Visitor("/wall-training", authorization: "Bearer nonsense");

        Assert.False(visitor.IsGuest);
        Assert.Null(visitor.Secret);
    }

    [Fact]
    public void SignedIn_TheSecretIsOnlyOffered_UntilCalledNotMine()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity("test"));

        Assert.Equal(Secret, Visitor("/wall-training", user).UnclaimedSecret);
        Assert.Null(Visitor("/wall-training", user, declined: true).UnclaimedSecret);
        Assert.Null(Visitor("/walls", user).UnclaimedSecret);
        Assert.Null(Visitor("/wall-training").UnclaimedSecret);
    }

    [Fact]
    public void TheCookie_IsNotForScripts_AndNotSentAcrossSites()
    {
        var http = new DefaultHttpContext();

        TrainingGuestCookie.Write(http, Secret);

        var cookie = http.Response.Headers.SetCookie.ToString().ToLowerInvariant();
        Assert.Contains("httponly", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("samesite=lax", cookie);
        Assert.StartsWith("__host-", cookie);
        Assert.Contains("path=/", cookie);
        Assert.DoesNotContain("domain=", cookie);
        Assert.Contains($"max-age={30 * 24 * 60 * 60}", cookie);
    }

    [Fact]
    public void AnAddress_GetsTenUploadsAnHour_OneAtATime_AndAnIPv6SubnetCountsAsOne()
    {
        using var limit = new GuestUploadLimit();
        var one = IPAddress.Parse("2001:db8:1:2::1");
        var same64 = IPAddress.Parse("2001:db8:1:2:ffff::9");

        using (var held = limit.TryEnter(one))
        {
            Assert.NotNull(held);
            Assert.Null(limit.TryEnter(same64));
        }

        for (var i = 1; i < GuestUploadLimit.PerHour; i++)
        {
            using var permit = limit.TryEnter(i % 2 == 0 ? one : same64);
            Assert.NotNull(permit);
        }

        Assert.Null(limit.TryEnter(one));
        using var elsewhere = limit.TryEnter(IPAddress.Parse("2001:db8:1:3::1"));
        Assert.NotNull(elsewhere);
    }

    private static IEnumerable<string> ControllerRoutes() =>
        from type in typeof(MeWallTrainingController).Assembly.GetTypes()
        where typeof(ControllerBase).IsAssignableFrom(type) && !type.IsAbstract
        from method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        from verb in method.GetCustomAttributes<HttpMethodAttribute>()
        let prefix = type.GetCustomAttribute<RouteAttribute>()?.Template
        select "/" + string.Join('/', new[] { prefix, verb.Template }.Where(p => !string.IsNullOrEmpty(p))).TrimStart('~', '/');

    private static TrainingVisitor Visitor(
        string path, ClaimsPrincipal? user = null, string? authorization = null, bool declined = false)
    {
        var http = new DefaultHttpContext();
        http.Request.Path = path;
        http.Request.Headers.Cookie = $"{TrainingGuestCookie.Name}={Secret}"
            + (declined ? $"; {TrainingGuestCookie.DeclinedName}=1" : string.Empty);
        if (authorization is not null)
        {
            http.Request.Headers.Authorization = authorization;
        }

        http.User = user ?? new ClaimsPrincipal(new ClaimsIdentity());
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(http);
        return new TrainingVisitor(accessor);
    }
}
