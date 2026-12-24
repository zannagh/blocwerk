// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Threading.RateLimiting;
using Blocwerk.Authentication.Endpoints;
using Blocwerk.Web.DeviceLinks;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// The per-address limit of the app's password sign-in (an IPv6 caller per /64, <see cref="FeedAddress"/>), its
/// per-login limit (<see cref="DevicePasswordSignInLimits"/>) and its instance setting
/// (<see cref="DeviceSignInOptions"/>). Both limits are far tighter than the device write bucket; the account lockout
/// (5 wrong tries, 15 minutes) stays the cap per account.
/// </summary>
public static class DevicePasswordSignInRateLimit
{
    public const string Policy = "device-password-signin";

    /// <summary>Attempts one client address may make per <see cref="Window"/>, successes included.</summary>
    public const int AttemptsPerWindow = 5;

    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddDevicePasswordSignIn(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(configuration.GetSection(DeviceSignInOptions.Section).Get<DeviceSignInOptions>() ?? new DeviceSignInOptions());
        services.AddSingleton<DevicePasswordSignInLimits>();
        return services.AddRateLimitPolicy(
            Policy,
            http => RateLimitPartition.GetFixedWindowLimiter(
                FeedAddress.PartitionOf(http.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = AttemptsPerWindow,
                    Window = Window,
                    QueueLimit = 0,
                    AutoReplenishment = true,
                }),
            (context, _) =>
            {
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                    .CreateLogger(typeof(DevicePasswordSignInRateLimit))
                    .LogWarning(
                        "Device password sign-in rate limit hit from {RemoteIp}",
                        context.HttpContext.Connection.RemoteIpAddress);
                return ValueTask.CompletedTask;
            });
    }
}
