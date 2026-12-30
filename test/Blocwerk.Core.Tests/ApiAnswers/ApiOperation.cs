// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>One operation of the described API, and what it says about its answers.</summary>
/// <param name="Method">The method in capitals.</param>
/// <param name="Path">The path with its parameters.</param>
/// <param name="Responses">The described responses by status.</param>
internal sealed record ApiOperation(string Method, string Path, JsonObject Responses)
{
    // The only two whose 202 is empty. The other 202 answers have a body, so one without a schema is not described yet.
    private static readonly HashSet<string> EmptyAccepted =
    [
        "POST /api/walls/{wallId}/refresh/{refreshId}/sort",
        "POST /api/walls/{wallId}/refresh/{refreshId}/start",
    ];

    /// <summary>Gets the name as the list and the messages spell it.</summary>
    public string Name => $"{Method} {Path}";

    /// <summary>
    /// Whether every success answer is described: with a schema that has content, or as empty, which only a 204 is, and
    /// the 202 of <see cref="EmptyAccepted"/>. Any other status without a schema is what an undescribed answer looks like.
    /// </summary>
    /// <returns>True when a client can tell what comes back.</returns>
    public bool SaysItsAnswer()
    {
        var statuses = Responses.Where(r => r.Key.StartsWith('2')).Select(r => r.Key).ToList();
        return statuses.Count > 0 && statuses.All(status =>
        {
            var schemas = Schemas(status);
            return schemas.Values.All(s => s is null)
                ? status == "204" || (status == "202" && EmptyAccepted.Contains(Name))
                : schemas.Values.All(AnswerSchema.HasContent);
        });
    }

    /// <summary>The schemas of a status by content type.</summary>
    /// <param name="status">The status, which the operation describes.</param>
    /// <returns>Empty for an answer without content; a null schema where only the content type is named.</returns>
    public IReadOnlyDictionary<string, JsonNode?> Schemas(string status) =>
        Responses[status]!["content"]?.AsObject().ToDictionary(c => c.Key, c => c.Value!["schema"])
        ?? new Dictionary<string, JsonNode?>();
}
