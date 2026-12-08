// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Blocwerk.Web;

/// <summary>
/// The OpenAPI document as JSON, built on the first request and kept for the life of the process: the routes cannot
/// change while it runs, and the route is anonymous, so no request should pay for walking the whole API again.
/// </summary>
internal sealed class OpenApiDocumentCache(IServiceProvider services)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private string? json;

    public async Task<string> GetAsync(CancellationToken ct)
    {
        if (json is not null)
        {
            return json;
        }

        await gate.WaitAsync(ct);
        try
        {
            if (json is null)
            {
                var provider = services.GetRequiredKeyedService<IOpenApiDocumentProvider>(OpenApiDescription.DocumentName);
                var document = await provider.GetOpenApiDocumentAsync(ct);
                json = await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1, ct);
            }

            return json;
        }
        finally
        {
            gate.Release();
        }
    }
}
