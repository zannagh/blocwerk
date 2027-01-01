// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Text.RegularExpressions;
using Blocwerk.Authentication.Services;
using Blocwerk.Authentication.View3D;
using Blocwerk.Web.Redaction;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Routing;

namespace Blocwerk.Core.Tests.Redaction;

/// <summary>
/// Every route and query parameter that takes free text is either hidden from logs and traces (<see cref="SecretUrlParts"/>)
/// or named here as open. A new one fails until somebody decided which.
/// </summary>
public sealed partial class SecretUrlPartsGuardTests
{
    private const string Sample = "s3cr3tSample";

    /// <summary>Route parameters that are no secret, whatever the route.</summary>
    private static readonly HashSet<string> OpenRouteParameters =
    [
        "date", // a training day
        "facetId", // a plane of a wall's 3D model
        "handle", // a person for one visit; opens nothing without the visit, which is hidden
        "kind", // the sort of a document
        "name", // a file of a scan, an import or a capture package
        "path", // a video's playlist or segment, a page of the offline client
        "sha", // the content hash of an image or document
        "sha256", // the content hash of a recognition model
        "source", // where a wall image comes from
        "view", // which crop of a check
    ];

    /// <summary>The same for a name that could be a secret on another route, as "parameter: route".</summary>
    private static readonly HashSet<string> OpenOnTheirRoute =
    [
        "key: /api/refreshes/{refreshId:guid}/review/{key}/{view}", // a question of a wall update's review
    ];

    /// <summary>Text query parameters that are no secret.</summary>
    private static readonly HashSet<string> OpenQueryKeys =
    [
        "v", // a file's hash, so a changed 3D shape is fetched anew; it grants nothing
        "notice", // the version number of the Wall Training text a visitor accepted
        // Where to go back to: a token inside that address is hidden like in any other.
        "returnUrl", "redirect_uri",

        // What a page shows or says.
        "apple", "at", "error", "kerror", "kiosk_pin_error", "link", "perror", "reopened", "reset", "saved", "show", "signup", "tab", "terror", "update", "view",
        "browse", "hold", "mine", "mode", "style", "pendingType", "keep", "correct", "prereleases", "device", "provider", "code_challenge_method", "frame",

        // The release the public roadmap shows.
        "release",

        // The hangboard session to go on with: answered only to the signed-in person whose it is.
        "session",

        // A past session's gym, whose id is its page's address too, and the grade that was tapped there.
        "gym", "grade",

        // The day whose boulders the app asks a gym for, a date like a training day's in its route.
        "day",

        // The floor and the section a gym's map shows: ids of what whoever opens the gym's page reads there anyway.
        "floor", "section",

        // What a gym's map is filtered to: hold colours and two grades.
        "color", "from", "to",

        // The colour entered when looking for a boulder of a section that is there already.
        "holdColor",

        // Lists, files and their labels.
        "after", "caption", "capturedAt", "folder", "label", "lod", "name", "page", "range", "status", "town",
    ];

    /// <summary>Files that read the query with a key the scan can't see (a constant, a parsed query), with the keys they read.</summary>
    private static readonly Dictionary<string, string[]> ComputedReads = new()
    {
        ["src/Blocwerk.Authentication/View3D/View3DSessionRedeemMiddleware.cs"] = [View3DViewerPaths.TokenQueryKey],
        ["src/Blocwerk.Web/Components/Layout/MainLayout.razor"] = ["kiosk_pin_error"],
        ["src/Blocwerk.Web/Components/Pages/Gyms/GymMapPart.razor.cs"] = ["floor", "section", "view", "color", "from", "to"],
        ["src/Blocwerk.Web/Components/Pages/Settings/DeleteAccount.razor"] = [AccountReauthRoutes.TicketQueryParameter],
    };

    [Fact]
    public void EveryFreeRouteParameter_IsHidden_OrNamedAsOpen()
    {
        var undecided = Routes().Distinct().SelectMany(route => FreeParameter().Matches(route)
            .Where(p => !IsHidden(route, p))
            .Select(p => (Name: p.Groups["name"].Value, Route: $"{p.Groups["name"].Value}: {route}"))).ToList();

        Same(OpenRouteParameters, undecided.Where(p => !OpenOnTheirRoute.Contains(p.Route)).Select(p => OpenRouteParameters.Contains(p.Name) ? p.Name : p.Route));
        Same(OpenOnTheirRoute, undecided.Select(p => p.Route).Where(OpenOnTheirRoute.Contains));
    }

    [Fact]
    public void AQueryReadWithAComputedKey_IsNamedWithItsKeys()
    {
        var files = SourceFiles().Where(f => ComputedRead().IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(FeedBulkSiteScanner.RepoRoot(), f).Replace('\\', '/'));

        Same(ComputedReads.Keys, files);
    }

    [Fact]
    public void EveryTextQueryParameter_IsHidden_OrNamedAsOpen()
    {
        var keys = QueryKeys().ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.All(["token", "code", "state", "ticket", "returnUrl"], known => Assert.Contains(known, keys));
        Same(OpenQueryKeys, keys.Where(k => SecretUrlParts.Redact($"?{k}={Sample}").Contains(Sample, StringComparison.Ordinal)));
    }

    // Both ways: nothing undecided, and nothing named that is gone or hidden by now.
    private static void Same(IEnumerable<string> open, IEnumerable<string> undecided)
    {
        var (named, found) = (open.ToHashSet(StringComparer.Ordinal), undecided.ToHashSet(StringComparer.Ordinal));
        var (missing, stale) = (string.Join(", ", found.Except(named)), string.Join(", ", named.Except(found)));
        Assert.True(missing.Length + stale.Length == 0, $"Neither hidden nor named as open: [{missing}]. Named as open, but gone or hidden: [{stale}].");
    }

    private static bool IsHidden(string route, Match parameter)
    {
        var address = route[..parameter.Index] + Sample + route[(parameter.Index + parameter.Length)..];
        return !SecretUrlParts.Redact(address).Contains(Sample, StringComparison.Ordinal);
    }

    // The mapped endpoints, and every route written in the sources: pages, controllers and routes held in constants.
    private static IEnumerable<string> Routes() =>
        ApiSurfaceAuthorizationTests.AllEndpoints().Select(e => e.RoutePattern.RawText ?? string.Empty)
            .Concat(Sources().SelectMany(text => RouteLiteral().Matches(text)).Select(m => m.Groups["route"].Value))
            .Select(r => "/" + r.TrimStart('~', '/'));

    // What pages, controllers and minimal APIs (their lambdas too) take from the query as text, and what code reads itself.
    private static IEnumerable<string> QueryKeys()
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        Assembly[] assemblies =
        [
            typeof(SecretUrlParts).Assembly,
            typeof(Blocwerk.Authentication.AuthenticationServices).Assembly,
            typeof(Blocwerk.Client.Pages.WallViewPage).Assembly,
        ];
        var types = assemblies.SelectMany(a => a.GetTypes()).ToList();
        var pages = types.SelectMany(t => t.GetProperties(All))
            .Where(p => p.PropertyType == typeof(string))
            .Select(p => (p.Name, From: p.GetCustomAttribute<SupplyParameterFromQueryAttribute>()))
            .Where(p => p.From is not null)
            .Select(p => p.From!.Name ?? p.Name);
        var handlers = types.SelectMany(t => t.GetMethods(All)).SelectMany(m => m.GetParameters())
            .Where(p => p.ParameterType == typeof(string))
            .Select(p => (p.Name, From: p.GetCustomAttribute<FromQueryAttribute>()))
            .Where(p => p.From is not null)
            .Select(p => p.From!.Name ?? p.Name!);
        return pages.Concat(handlers).Concat(InferredKeys(types)).Concat(ComputedReads.Values.SelectMany(k => k)).Concat(Sources().SelectMany(text => QueryRead().Matches(text)).Select(m => m.Groups["key"].Value));
    }

    // Text a handler takes without saying from where, and that its route does not hold: read from the query too.
    private static IEnumerable<string> InferredKeys(IEnumerable<Type> types)
    {
        var mapped = ApiSurfaceAuthorizationTests.AllEndpoints()
            .Where(e => e.Metadata.GetMetadata<ControllerActionDescriptor>() is null)
            .Select(e => (Method: e.Metadata.GetMetadata<MethodInfo>(), Route: e.RoutePattern.RawText ?? string.Empty));
        var actions = types.Where(t => typeof(ControllerBase).IsAssignableFrom(t))
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any())
                .Select(m => (Method: (MethodInfo?)m, Route: string.Join('/', t.GetCustomAttributes().Concat(m.GetCustomAttributes())
                    .OfType<IRouteTemplateProvider>().Select(r => r.Template)))));
        return mapped.Concat(actions)
            .SelectMany(h => (h.Method?.GetParameters() ?? [])
                .Where(p => p.ParameterType == typeof(string)
                    && !p.GetCustomAttributes().Any(a => a.GetType().Name.StartsWith("From", StringComparison.Ordinal))
                    && !Regex.IsMatch(h.Route, $@"\{{\*{{0,2}}{p.Name}\b", RegexOptions.IgnoreCase))
                .Select(p => p.Name!));
    }

    private static IEnumerable<string> Sources() => SourceFiles().Select(File.ReadAllText);

    private static IEnumerable<string> SourceFiles() =>
        Directory.EnumerateFiles(Path.Combine(FeedBulkSiteScanner.RepoRoot(), "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !Path.GetFileName(f).StartsWith("ApiDocsData", StringComparison.Ordinal));

    // {token}, {*path}, {name:length(64)}: free text. An id or a number ({wallId:guid}) holds no secret.
    [GeneratedRegex(@"\{\*{0,2}(?<name>\w+)(?::(?!guid|int|long|bool)[^{}]*)?\??\}")]
    private static partial Regex FreeParameter();

    [GeneratedRegex(@"(?:@page\s+|\b(?:Route|Http(?:Get|Post|Put|Patch|Delete))\(\s*|\bMap\w+\(\s*|\bconst string \w+\s*=\s*)""(?<route>[^""\s]*\{[^""\s]*)""")]
    private static partial Regex RouteLiteral();

    [GeneratedRegex(@"\bQuery(?:\[|\.TryGetValue\(|\.ContainsKey\()""(?<key>\w+)""")]
    private static partial Regex QueryRead();

    [GeneratedRegex(@"\bQuery(?:\[|\.TryGetValue\(|\.ContainsKey\()(?!"")|\bParse(?:Nullable)?Query(?:String)?\(")]
    private static partial Regex ComputedRead();
}
