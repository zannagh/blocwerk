// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>
/// The checked-in description of the app's API (<c>docs/openapi/blocwerk-v1.json</c>), read operation by operation, and the
/// list of those that do not say yet what they answer.
/// </summary>
internal static class ApiDocument
{
    private static readonly string[] Methods = ["get", "head", "put", "post", "patch", "delete"];

    private static readonly Lazy<JsonObject> Root = new(() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Folder(), "..", "..", "..", "docs", "openapi", "blocwerk-v1.json")))!.AsObject());

    private static readonly Lazy<IReadOnlyList<ApiOperation>> All = new(() =>
    [
        .. Root.Value["paths"]!.AsObject().SelectMany(path => path.Value!.AsObject()
            .Where(member => Methods.Contains(member.Key))
            .Select(member => new ApiOperation(member.Key.ToUpperInvariant(), path.Key, member.Value!["responses"]!.AsObject()))),
    ]);

    /// <summary>Gets every described operation.</summary>
    public static IReadOnlyList<ApiOperation> Operations => All.Value;

    /// <summary>Gets the named schemas the operations refer to.</summary>
    public static JsonObject Schemas => Root.Value["components"]!["schemas"]!.AsObject();

    /// <summary>The operation that answers <paramref name="path"/>; a path spelled out wins over one with a parameter.</summary>
    /// <param name="method">The request's method.</param>
    /// <param name="path">The request's path, without its query.</param>
    /// <returns>The operation, or null when the description has none.</returns>
    public static ApiOperation? Find(string method, string path)
    {
        var asked = path.Split('/');
        return Operations
            .Where(o => o.Method == method && Matches(o.Path.Split('/'), asked))
            .MinBy(o => o.Path.Count(c => c == '{'));
    }

    /// <summary>Reads the list of operations without an answer, as "GET /api/v1/…".</summary>
    /// <returns>The entries; lines starting with # are left out.</returns>
    public static IReadOnlyList<string> WithoutAnswer() =>
    [
        .. File.ReadAllLines(Path.Combine(Folder(), "operations-without-answer.txt"))
            .Where(line => line.Length > 0 && !line.StartsWith('#')),
    ];

    private static bool Matches(string[] template, string[] asked) =>
        template.Length == asked.Length
        && template.Zip(asked).All(s => s.First.StartsWith('{') || string.Equals(s.First, s.Second, StringComparison.OrdinalIgnoreCase));

    private static string Folder([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
