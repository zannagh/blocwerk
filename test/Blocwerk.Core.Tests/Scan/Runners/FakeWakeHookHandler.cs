// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Text.Json.Nodes;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>The wake hook: records each call and answers with <see cref="Status"/> (or never, with <see cref="Hang"/>).</summary>
internal sealed class FakeWakeHookHandler : HttpMessageHandler
{
    /// <summary>The calls so far: the parsed JSON body and the Authorization header.</summary>
    public List<(JsonObject Body, string? Authorization)> Calls { get; } = [];

    /// <summary>The status every call is answered with.</summary>
    public HttpStatusCode Status { get; set; } = HttpStatusCode.Accepted;

    /// <summary>Never answer (until the caller gives up).</summary>
    public bool Hang { get; set; }

    /// <summary>The calls whose action is <paramref name="action"/>.</summary>
    public List<JsonObject> Of(string action) => Calls.Where(c => (string?)c.Body["action"] == action).Select(c => c.Body).ToList();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject();
        Calls.Add((body, request.Headers.Authorization?.ToString()));
        if (Hang)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        return new HttpResponseMessage(Status);
    }
}
