// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>A wall service that can search in the background, as the server's does.</summary>
internal sealed class FirstPhotoRig : IDisposable
{
    private readonly ServiceProvider provider;

    public FirstPhotoRig(WallTestHarness h)
    {
        var worker = new WallService(h.DbContextFactory, h.CurrentUser, h.HoldDetection, h.ActivityLog,
            NullLogger<WallService>.Instance, pushNotificationService: Push);
        provider = new ServiceCollection().AddSingleton<IWallService>(worker).BuildServiceProvider();
        Walls = new WallService(h.DbContextFactory, h.CurrentUser, h.HoldDetection, h.ActivityLog,
            NullLogger<WallService>.Instance, searchJobs: Jobs, scopeFactory: provider.GetRequiredService<IServiceScopeFactory>());
    }

    public HoldSearchJobs Jobs { get; } = new();

    public IPushNotificationService Push { get; } = Substitute.For<IPushNotificationService>();

    public IWallService Walls { get; }

    public async Task SearchEndedAsync(Guid wallId)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (Jobs.Get(wallId)!.Active)
        {
            await Task.Delay(20, timeout.Token);
        }
    }

    public void Dispose()
    {
        Jobs.Dispose();
        provider.Dispose();
    }
}
