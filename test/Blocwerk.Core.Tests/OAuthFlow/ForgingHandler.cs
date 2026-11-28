// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;

namespace Blocwerk.Core.Tests.OAuthFlow;

/// <summary>
/// The code exchange's view of <c>/token</c>: the real endpoint, or, while <see cref="OAuthFlowTestHost.ForgedToken"/>
/// is set, somebody else answering in its place (a host header pointing elsewhere).
/// </summary>
internal sealed class ForgingHandler(OAuthFlowTestHost host, HttpMessageHandler server) : DelegatingHandler(server)
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (host.ForgedToken is { } forged)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($$"""{"access_token":"{{forged}}"}"""),
            });
        }

        return base.SendAsync(request, ct);
    }
}
