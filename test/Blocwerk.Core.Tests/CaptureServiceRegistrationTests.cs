// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Authentication;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Recognition.Remote;
using Blocwerk.HoldDetection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The capture service and everything built on it resolve from the registrations the web host starts with (the same
/// calls as <c>Program</c>: core, sign-in, hold detection, recognition mode), without stand-ins: a registration that goes
/// missing fails here, not on the first request.
/// </summary>
public sealed class CaptureServiceRegistrationTests
{
    [Fact]
    public void TheCaptureService_AndEveryServiceBuiltOnIt_ResolveFromTheAppsRegistrations()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.ConfigureCoreServices(out var settings)
            .ConfigureAuthenticationAndAuthorization(settings)
            .ConfigureHoldDetection(settings.HoldDetection)
            .UseRecognitionMode();
        builder.Services.AddHttpContextAccessor();
        var dependents = Dependents(builder.Services, typeof(IWallCaptureService));
        using var provider = builder.Services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();

        Assert.IsType<WallCaptureService>(scope.ServiceProvider.GetRequiredService<IWallCaptureService>());
        Assert.Contains(typeof(ICapturePanelPhotoService), dependents);
        Assert.Contains(typeof(Blocwerk.Core.Refresh.IWallRefreshService), dependents);
        Assert.Contains(typeof(IWall3DViewService), dependents);
        Assert.All(dependents, type => Assert.NotNull(scope.ServiceProvider.GetRequiredService(type)));
    }

    /// <summary>The service types whose implementation takes <paramref name="root"/> in its constructor, directly or through another.</summary>
    private static List<Type> Dependents(IServiceCollection services, Type root)
    {
        var found = new HashSet<Type> { root };
        var grew = true;
        while (grew)
        {
            grew = false;
            foreach (var descriptor in services)
            {
                if (descriptor.ServiceType == typeof(IHostedService) || descriptor.IsKeyedService || descriptor.ImplementationType is not { } implementation)
                {
                    continue;
                }

                var takesOne = implementation.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
                    .SelectMany(c => c.GetParameters())
                    .Any(p => found.Contains(p.ParameterType));
                grew |= takesOne && found.Add(descriptor.ServiceType);
            }
        }

        found.Remove(root);
        return found.OrderBy(t => t.FullName).ToList();
    }
}
