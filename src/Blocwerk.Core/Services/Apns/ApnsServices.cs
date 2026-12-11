// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Services.Apns;

/// <summary>Registers the APNs channel: options from the <c>Apns</c> section, the queue, the token registry and the sender.</summary>
public static class ApnsServices
{
    /// <summary>Adds APNs. Missing keys are not an error: the sender logs once and sends nothing.</summary>
    public static IServiceCollection AddApns(this IServiceCollection services, IConfiguration configuration, bool staging)
    {
        var options = configuration.GetSection("Apns").Get<ApnsOptions>() ?? new ApnsOptions();
        options.Suppressed = staging;
        services.AddSingleton(options);
        services.AddSingleton<ApnsSendQueue>();
        services.AddSingleton<ApnsDeviceRegistry>();
        services.AddHostedService<ApnsSenderBackgroundService>();

        // One long-lived HTTP/2 connection pool to Apple; requests ask for HTTP/2 exactly (ApnsClient).
        services.AddHttpClient(ApnsSenderBackgroundService.HttpClientName, client =>
            {
                client.DefaultRequestVersion = HttpVersion.Version20;
                client.DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                EnableMultipleHttp2Connections = true,
                PooledConnectionLifetime = TimeSpan.FromMinutes(30),
            });
        return services;
    }
}
