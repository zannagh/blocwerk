// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Diagnostics;

namespace Blocwerk.Web;

/// <summary>
/// Logs an HTTP request that took longer than a second at Warning (method, path without the query, status, time, and the
/// three headers that tell a page's enhanced navigation, a worker's navigation preload and a plain navigation apart).
/// </summary>
public static class SlowRequestLogging
{
    public static readonly TimeSpan Threshold = TimeSpan.FromSeconds(1);

    public static void UseSlowRequestLogging(this WebApplication app)
    {
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Blocwerk.SlowRequests");
        app.Use(async (context, next) =>
        {
            var started = Stopwatch.GetTimestamp();
            try
            {
                await next();
            }
            finally
            {
                var elapsed = Stopwatch.GetElapsedTime(started);
                if (elapsed >= Threshold && IsMeasurable(context))
                {
                    logger.LogWarning(
                        "Slow request: {Method} {Path} -> {Status} in {ElapsedMs} ms (enhanced-nav {EnhancedNav}, fetch-mode {FetchMode}, preload {NavigationPreload})",
                        context.Request.Method,
                        context.Request.Path.Value,
                        context.Response.StatusCode,
                        (long)elapsed.TotalMilliseconds,
                        context.Request.Headers["Blazor-Enhanced-Nav"].ToString(),
                        context.Request.Headers["Sec-Fetch-Mode"].ToString(),
                        context.Request.Headers.ContainsKey("Service-Worker-Navigation-Preload"));
                }
            }
        });
    }

    // A circuit's websocket and long polling, and an upload of a few MB over a phone connection, legitimately take long.
    // So does a route that is a long poll by design: it says so itself with LongPollEndpoint metadata.
    internal static bool IsMeasurable(HttpContext context) =>
        !context.WebSockets.IsWebSocketRequest &&
        context.GetEndpoint()?.Metadata.GetMetadata<LongPollEndpoint>() is null &&
        !context.Request.Path.StartsWithSegments("/_blazor") &&
        !(context.Request.ContentLength > 1_000_000);
}
