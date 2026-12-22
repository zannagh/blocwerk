// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Text.RegularExpressions;
using Blocwerk.Web.Redaction;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests.Redaction;

/// <summary>
/// Every route and query parameter that takes free text is either hidden from logs and traces (<see cref="SecretUrlParts"/>)
/// or named here as open. A new one fails until somebody decided which.
/// </summary>
public sealed partial class SecretUrlPartsGuardTests
{
    private const string Sample = "s3cr3tSample";

    /// <summary>Route parameters that are no secret, as "parameter: route".</summary>
    private static readonly HashSet<string> OpenRouteParameters = [];

    /// <summary>Text query parameters that are no secret.</summary>
    private static readonly HashSet<string> OpenQueryKeys = [];

    [Fact]
    public void EveryFreeRouteParameter_IsHidden_OrNamedAsOpen()
    {
        var undecided = Routes().Distinct().SelectMany(route => FreeParameter().Matches(route)
            .Where(p => !IsHidden(route, p))
            .Select(p => $"{p.Groups["name"].Value}: {route}"));

        Same(OpenRouteParameters, undecided);
    }

    [Fact]
    public void EveryTextQueryParameter_IsHidden_OrNamedAsOpen()
    {
        var keys = QueryKeys().ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.All(["token", "code", "state", "ticket", "returnUrl"], known => Assert.Contains(known, keys));
        Same(OpenQueryKeys, keys.Where(k => SecretUrlParts.Redact($"?{k}={Sample}").Contains(Sample, StringComparison.Ordinal)));
    }

    // Both ways: nothing undecided, and nothing named that is gone or hidden by now.
    private static void Same(IEnumerable<string> open, IEnumerable<string> undecided) => Assert.Equal(
        string.Join('\n', open.Order(StringComparer.Ordinal)),
        string.Join('\n', undecided.Distinct().Order(StringComparer.Ordinal)));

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
        return pages.Concat(handlers).Concat(Sources().SelectMany(text => QueryRead().Matches(text)).Select(m => m.Groups["key"].Value));
    }

    private static IEnumerable<string> Sources() =>
        Directory.EnumerateFiles(Path.Combine(FeedBulkSiteScanner.RepoRoot(), "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !Path.GetFileName(f).StartsWith("ApiDocsData", StringComparison.Ordinal))
            .Select(File.ReadAllText);

    // {token}, {*path}, {name:length(64)}: free text. An id or a number ({wallId:guid}) holds no secret.
    [GeneratedRegex(@"\{\*{0,2}(?<name>\w+)(?::(?!guid|int|long|bool)[^{}]*)?\??\}")]
    private static partial Regex FreeParameter();

    [GeneratedRegex(@"(?:@page\s+|\b(?:Route|Http(?:Get|Post|Put|Patch|Delete))\(\s*|\bMap\w+\(\s*|\bconst string \w+\s*=\s*)""(?<route>[^""\s]*\{[^""\s]*)""")]
    private static partial Regex RouteLiteral();

    [GeneratedRegex(@"\bQuery(?:\[|\.TryGetValue\(|\.ContainsKey\()""(?<key>\w+)""")]
    private static partial Regex QueryRead();
}
