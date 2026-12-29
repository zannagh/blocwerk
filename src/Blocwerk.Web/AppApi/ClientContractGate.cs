// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.Net.Http.Headers;

namespace Blocwerk.Web.AppApi;

/// <summary>
/// Puts the served contract versions on every answer, and refuses an API request from a client older than them with
/// <c>426</c>. A newer client is answered (it sees the version and says the server is older), and so is one that says
/// nothing: apps before the header, scripts and browsers.
/// </summary>
public sealed class ClientContractGate
{
    /// <summary>The header naming the contract version the server implements.</summary>
    public const string ContractHeader = "X-Blocwerk-Contract";

    /// <summary>The header naming the oldest contract version the server still serves.</summary>
    public const string OldestContractHeader = "X-Blocwerk-Contract-Oldest";

    private static readonly Version Oldest = Version.Parse(AppApiContract.OldestServed);

    private readonly RequestDelegate next;

    public ClientContractGate(RequestDelegate next)
    {
        this.next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // On the way out, so that an error page that reset the response carries them too.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[ContractHeader] = AppApiContract.Version;
            context.Response.Headers[OldestContractHeader] = AppApiContract.OldestServed;
            return Task.CompletedTask;
        });

        // The runners have a protocol of their own.
        var path = context.Request.Path;
        if (!path.StartsWithSegments("/api") || path.StartsWithSegments("/api/runners"))
        {
            await next(context);
            return;
        }

        var header = context.Request.Headers[ClientContract.HeaderName].ToString();

        // Without the header only a key or the app's user agent tells a client from a browser loading a picture.
        var userAgent = context.Request.Headers.UserAgent.ToString();
        if (header.Length > 0 || context.Request.Headers.Authorization.Count > 0 || ClientContractMetrics.IsAppUserAgent(userAgent))
        {
            ClientContractMetrics.Record(header, userAgent);
        }

        if (ClientContract.Parse(header)?.IsOlderThan(Oldest) == true && !path.StartsWithSegments(AppApiEndpoints.InfoRoute))
        {
            context.Response.StatusCode = StatusCodes.Status426UpgradeRequired;
            context.Response.Headers[HeaderNames.CacheControl] = "no-store";
            await context.Response.WriteAsJsonAsync(
                new ClientUpdateRequiredResponse("This app is too old for this server. Update the app.", AppApiContract.OldestServed),
                context.RequestAborted);
            return;
        }

        await next(context);
    }
}
