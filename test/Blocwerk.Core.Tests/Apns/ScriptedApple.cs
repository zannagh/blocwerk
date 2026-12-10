// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;

namespace Blocwerk.Core.Tests.Apns;

/// <summary>Answers each request with the next scripted (status, reason) and records the requests.</summary>
internal sealed class ScriptedApple : HttpMessageHandler
{
    private readonly Queue<(HttpStatusCode Status, string? Reason)> answers;

    public ScriptedApple(params (HttpStatusCode Status, string? Reason)[] answers)
    {
        this.answers = new Queue<(HttpStatusCode, string?)>(answers);
    }

    public List<(HttpRequestMessage Request, string Body)> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((request, body));
        var (status, reason) = answers.Count > 0 ? answers.Dequeue() : (HttpStatusCode.OK, null);
        var response = new HttpResponseMessage(status);
        if (reason is not null)
        {
            response.Content = new StringContent($$"""{"reason":"{{reason}}"}""");
        }

        return response;
    }
}
