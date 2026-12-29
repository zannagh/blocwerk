// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Blocwerk.Web;

namespace Blocwerk.Core.Tests;

/// <summary>
/// What the checked-in OpenAPI document (<c>docs/openapi/blocwerk-v1.json</c>) promises clients. CI regenerates it from
/// the running app, so what holds for the file holds for the server.
/// </summary>
public class OpenApiDocumentFileTests
{
    private static readonly string[] Methods = ["get", "head", "put", "post", "patch", "delete"];

    private static readonly Lazy<JsonObject> Document = new(() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "docs", "openapi", "blocwerk-v1.json")))!.AsObject());

    [Fact]
    public void ItCarriesTheContractVersion() =>
        Assert.Equal(AppApiContract.Version, (string?)Document.Value["info"]!["version"]);

    [Fact]
    public void EveryOperation_HasItsOwnOperationId_AndSaysHowToSignIn()
    {
        var operations = Operations().ToList();

        Assert.All(operations, o => Assert.Matches("^[a-zA-Z][a-zA-Z0-9]*$", (string?)o["operationId"]));
        Assert.All(operations, o => Assert.NotNull(o["security"]));
        Assert.Equal(operations.Count, operations.Select(o => (string)o["operationId"]!).Distinct().Count());
    }

    [Theory]
    [InlineData("/api/device-link/token", "post")]
    [InlineData("/api/device-link/password", "post")]
    [InlineData("/api/device-link/apple", "post")]
    [InlineData("/api/device-link/apple/nonce", "post")]
    [InlineData("/api/v1/public-walls", "get")]
    [InlineData("/api/gyms/visitor", "get")]
    [InlineData("/api/gyms/{gymId}/visitor", "get")]
    [InlineData("/api/gyms/{gymId}/sections/{sectionId}/visitor", "get")]
    [InlineData("/api/gyms/{gymId}/boulders/{boulderId}/visitor", "get")]
    [InlineData("/api/beta-videos/{videoId}", "get")]
    [InlineData("/api/beta-videos/{videoId}/thumbnail", "get")]
    [InlineData("/api/users/{userId}/avatar", "get")]
    [InlineData("/api/hold-products/{productId}/image", "get")]
    [InlineData("/api/me/cache-summary", "get")]
    [InlineData("/api/walls/{wallId}/visitor", "get")]
    [InlineData("/api/walls/{wallId}/boulders/{boulderId}/visitor", "get")]
    [InlineData("/api/walls/{wallId}/boulders/{boulderId}/visit", "get")]
    [InlineData("/api/walls/{wallId}/visits/{visit}/boulders/{boulderId}/comments", "get")]
    [InlineData("/api/walls/{wallId}/visits/{visit}/boulders/{boulderId}/videos", "get")]
    [InlineData("/api/walls/{wallId}/visits/{visit}/avatars/{handle}", "get")]
    [InlineData("/api/v1/info", "get")]
    public void TheAppsRoutesOutsideTheApiKeySurface_AreDescribed_AsNeedingNoKey(string path, string method)
    {
        var operation = Document.Value["paths"]![path]?[method];

        Assert.NotNull(operation);
        Assert.Empty(operation["security"]!.AsArray());
    }

    [Theory]
    [InlineData("/api/walls/{wallId}/manifest", """[{"apiKey":[]},{}]""")]
    [InlineData("/api/walls/{wallId}/a/{sha}", """[{"apiKey":[]},{}]""")]
    [InlineData("/api/v1/me/walls", """[{"apiKey":[]}]""")]
    public void AKeyRoute_SaysWhetherItAlsoAnswersWithoutOne(string path, string security) =>
        Assert.Equal(security, Document.Value["paths"]![path]!["get"]!["security"]!.ToJsonString());

    [Theory]
    [InlineData("GET", "api/v1/walls/{wallId}/hold-products", "getApiV1WallsByWallIdHoldProducts")]
    [InlineData("POST", "/api/device-link/apple/nonce", "postApiDeviceLinkAppleNonce")]
    [InlineData("GET", "/api/walls/{wallId:guid}/a/{sha:length(64)}", "getApiWallsByWallIdABySha")]
    [InlineData("GET", "api/v1/things/{id:guid?}/{**path}", "getApiV1ThingsByIdByPath")]
    public void AnOperationId_ComesFromTheMethodAndThePath(string method, string path, string expected) =>
        Assert.Equal(expected, OpenApiOperations.OperationId(method, path));

    private static IEnumerable<JsonObject> Operations() =>
        Document.Value["paths"]!.AsObject()
            .SelectMany(path => path.Value!.AsObject())
            .Where(member => Methods.Contains(member.Key))
            .Select(member => member.Value!.AsObject());

    private static string RepositoryRoot([CallerFilePath] string file = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", ".."));
}
