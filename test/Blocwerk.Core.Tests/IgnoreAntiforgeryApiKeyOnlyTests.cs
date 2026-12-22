// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Authentication.Controllers;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A write is safe without <c>[ValidateAntiForgeryToken]</c> only where no browser cookie can authorize it: it must pin
/// the API-key scheme (a bearer header a cross-site form cannot send) and must not be anonymous. Every controller write of
/// the app and of the sign-in library is held to that, whether or not it says <c>[IgnoreAntiforgeryToken]</c>: without
/// either attribute nothing checks a token. A new write that a cookie reaches unchecked fails here.
/// </summary>
/// <remarks>
/// Code scanning leaves this rule to this test (<c>.github/codeql/codeql-config.yml</c>). Minimal-API endpoints are not
/// controllers, and neither of the two sees them.
/// </remarks>
public class IgnoreAntiforgeryApiKeyOnlyTests
{
    /// <summary>The writes with neither, and what protects each. Anything added here needs an argument of its own.</summary>
    private static readonly Dictionary<string, string> Exempt = new()
    {
        [$"{nameof(KioskController)}.{nameof(KioskController.Release)}"] =
            "Only takes privilege away: it signs the acting member out and redirects. Its token went stale under the idle "
            + "timer and stranded a tablet on a 400; KioskReleaseAntiforgeryTests also pins its same-origin check.",
        [$"{nameof(AccountController)}.{nameof(AccountController.LogoutByForm)}"] =
            "Checks the token itself, so that signing out of an expired session still finishes.",
        [$"{nameof(AppleCallbackController)}.{nameof(AppleCallbackController.Callback)}"] =
            "Cross-site by design: Apple posts here. The single-use state protects it, and it only parks the code.",
        [$"{nameof(VisitApiController)}.{nameof(VisitApiController.Start)}"] =
            "Checks the token itself, after the answers that need none.",
        [$"{nameof(AppleSignInController)}.{nameof(AppleSignInController.Nonce)}"] =
            "Reads no cookie and hands the caller a nonce, nothing else.",
        [$"{nameof(AppleSignInController)}.{nameof(AppleSignInController.SignIn)}"] =
            "The token Apple signed, in a JSON body, is the credential; no cookie can stand in for it.",
        [$"{nameof(DeviceLinkTokenController)}.{nameof(DeviceLinkTokenController.Exchange)}"] =
            "The single-use code, in a JSON body, is the credential; no cookie can stand in for it.",
        [$"{nameof(DevicePasswordSignInController)}.{nameof(DevicePasswordSignInController.SignIn)}"] =
            "The login and password, in a JSON body, are the credential; no cookie can stand in for them.",
    };

    public static TheoryData<string> UncheckedWrites()
    {
        var data = new TheoryData<string>();
        foreach (var name in Unchecked().Where(name => !Exempt.ContainsKey(name)))
        {
            data.Add(name);
        }

        return data;
    }

    [Fact]
    public void TheOneReviewWrites_AreAmongTheCheckedActions()
    {
        var names = UncheckedWrites().Select(row => (string)row[0]).ToList();

        Assert.Contains($"{nameof(WallRefreshApiController)}.{nameof(WallRefreshApiController.AnswerReview)}", names);
        Assert.Contains($"{nameof(WallRefreshApiController)}.{nameof(WallRefreshApiController.AcceptReviewGroup)}", names);
    }

    [Fact]
    public void EveryExemption_IsStillAWriteWithoutTheCheck() =>
        Assert.Equal(Exempt.Keys.Order(StringComparer.Ordinal), Unchecked().Where(Exempt.ContainsKey).Order(StringComparer.Ordinal));

    [Theory]
    [MemberData(nameof(UncheckedWrites))]
    public void AWriteWithoutAnAntiforgeryCheck_IsAuthorizedByTheApiKeySchemeOnly(string name)
    {
        var (controller, action) = Writes().Single(w => $"{w.Controller.Name}.{w.Action.Name}" == name);
        var authorize = controller.GetCustomAttributes<AuthorizeAttribute>(inherit: true)
            .Concat(action.GetCustomAttributes<AuthorizeAttribute>(inherit: true))
            .ToList();

        Assert.NotEmpty(authorize);
        Assert.All(authorize, a => Assert.Equal(ApiKeyAuthenticationHandler.SchemeName, a.AuthenticationSchemes));
        Assert.Null(controller.GetCustomAttribute<AllowAnonymousAttribute>(inherit: true));
        Assert.Null(action.GetCustomAttribute<AllowAnonymousAttribute>(inherit: true));
    }

    private static IEnumerable<string> Unchecked() =>
        Writes().Where(w => !Validates(w.Controller, w.Action)).Select(w => $"{w.Controller.Name}.{w.Action.Name}");

    /// <summary>An <c>[IgnoreAntiforgeryToken]</c> beside the check wins, so it counts as unchecked.</summary>
    private static bool Validates(Type controller, MethodInfo action) =>
        Has<ValidateAntiForgeryTokenAttribute>(controller, action) && !Has<IgnoreAntiforgeryTokenAttribute>(controller, action);

    private static bool Has<T>(Type controller, MethodInfo action)
        where T : Attribute =>
        controller.GetCustomAttribute<T>(inherit: true) is not null || action.GetCustomAttribute<T>(inherit: true) is not null;

    private static IEnumerable<(Type Controller, MethodInfo Action)> Writes() =>
        new[] { typeof(WallRefreshApiController).Assembly, typeof(AccountController).Assembly }
            .SelectMany(assembly => assembly.GetTypes())
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(ControllerBase).IsAssignableFrom(t))
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => m.GetCustomAttributes<HttpMethodAttribute>(inherit: true)
                    .Any(h => h.HttpMethods.Any(v => v is not ("GET" or "HEAD" or "OPTIONS"))))
                .Select(m => (t, m)));
}
