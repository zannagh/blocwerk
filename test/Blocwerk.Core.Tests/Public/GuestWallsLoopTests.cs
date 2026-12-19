// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Web.Endpoints;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Tests.Public;

/// <summary>The background check behind the guest entry must outlive every failure and say little about it.</summary>
public sealed class GuestWallsLoopTests
{
    [Fact]
    public async Task AnUnexpectedFailureNeverStopsTheLoopAndIsLoggedOncePerChangeOfState()
    {
        using var h = new WallTestHarness();
        var root = new SwitchableRootDbContextFactory(h.RootContextFactory) { Failing = true };
        var settings = new BlocwerkSettings(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Blocwerk:DemoWallId"] = Guid.NewGuid().ToString() }).Build());
        var log = new CapturingLogger<GuestWalls>();
        var reads = new PublicOnlyDbContextFactory(root, PublicWallsSwitch.On);
        using var guests = new GuestWalls(reads, new PublicWallSet(TimeSpan.Zero), root, settings, log, TimeSpan.FromMilliseconds(10));

        await guests.StartAsync(default);
        await WaitForAsync(() => Count(log, LogLevel.Warning) == 1);
        await Task.Delay(150);
        Assert.Equal(1, Count(log, LogLevel.Warning));
        Assert.False(guests.ExecuteTask!.IsCompleted);
        Assert.False(guests.Available);

        root.Failing = false;
        await WaitForAsync(() => Count(log, LogLevel.Information) == 1);
        root.Failing = true;
        await WaitForAsync(() => Count(log, LogLevel.Warning) == 2);
        await Task.Delay(150);
        Assert.Equal(2, Count(log, LogLevel.Warning));
        Assert.Equal(1, Count(log, LogLevel.Information));

        await guests.StopAsync(default);
        Assert.True(guests.ExecuteTask.IsCompleted);
        Assert.False(guests.ExecuteTask.IsFaulted);
    }

    private static int Count(CapturingLogger<GuestWalls> log, LogLevel level) => log.Lines.Count(l => l.Level == level);

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(25);
        }

        Assert.True(condition(), "the condition was not reached in time");
    }
}
