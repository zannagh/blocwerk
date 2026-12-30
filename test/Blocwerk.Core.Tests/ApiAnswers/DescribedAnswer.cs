// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text.Json;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>
/// Compares a real answer with what the API description says about it: status, content type and, for JSON, every field. A
/// declared answer can be wrong, and the generated description repeats the mistake; only the answer itself shows it.
/// </summary>
internal static class DescribedAnswer
{
    private const string Json = "application/json";

    // How the description names a file of any type (photos, clips): OpenAPI support has no wildcard.
    private const string AnyFile = "application/octet-stream";

    /// <summary>Fails unless the answer is a success and is what the description says.</summary>
    /// <param name="response">The answer of a test server, with the request it belongs to.</param>
    /// <returns>A task.</returns>
    public static async Task AssertAsync(HttpResponseMessage response)
    {
        var difference = await DifferenceAsync(response);
        Assert.True(difference is null, $"{response.RequestMessage!.Method} {response.RequestMessage.RequestUri!.AbsolutePath}: {difference}");
    }

    /// <summary>How the answer differs from its description.</summary>
    /// <param name="response">The answer of a test server, with the request it belongs to.</param>
    /// <returns>The difference, or null.</returns>
    public static async Task<string?> DifferenceAsync(HttpResponseMessage response)
    {
        var request = response.RequestMessage!;
        if (!response.IsSuccessStatusCode)
        {
            return $"answered {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}";
        }

        if (ApiDocument.Find(request.Method.Method, request.RequestUri!.AbsolutePath) is not { } operation)
        {
            return "is not described";
        }

        var status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
        if (!operation.Responses.ContainsKey(status))
        {
            return $"answered {status}, described are {string.Join(", ", operation.Responses.Select(r => r.Key))}";
        }

        var schemas = operation.Schemas(status);
        var type = response.Content.Headers.ContentType?.MediaType;
        if (schemas.Values.All(s => s is null))
        {
            var length = (await response.Content.ReadAsByteArrayAsync()).Length;
            return length == 0 ? null : $"answered {status} with {length} bytes, described as empty";
        }

        if (type is null || !(schemas.ContainsKey(type) || (type != Json && schemas.ContainsKey(AnyFile))))
        {
            return $"sent {type ?? "no content type"}, described is {string.Join(", ", schemas.Keys)}";
        }

        if (type != Json)
        {
            return null;
        }

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return AnswerSchema.Mismatch(schemas[type]!, body.RootElement);
    }
}
