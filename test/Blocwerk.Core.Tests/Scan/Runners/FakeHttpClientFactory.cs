// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>Hands out clients over one handler (kept alive across clients), counting them.</summary>
internal sealed class FakeHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    /// <summary>How many clients were made.</summary>
    public int Created { get; private set; }

    public HttpClient CreateClient(string name)
    {
        Created++;
        return new HttpClient(handler, disposeHandler: false);
    }
}
