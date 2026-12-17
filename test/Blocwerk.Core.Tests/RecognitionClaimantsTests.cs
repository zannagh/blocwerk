// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;

namespace Blocwerk.Core.Tests;

/// <summary>Which worker processes of the instance runner count for splitting an outline batch.</summary>
public class RecognitionClaimantsTests
{
    private static readonly GpuRunner Row = new()
    {
        Name = "pod",
        KeyHash = "hash",
        KeyPrefix = "bwr_",
        Scope = RunnerScope.Instance,
        Capabilities = RecognitionKinds.OutlineHolds,
        MemoryBudgetMb = 2048,
    };

    [Fact]
    public void AProcessAfterARestart_ReplacesTheOldOne_ButTwoLiveOnesBothCount()
    {
        var clock = new MutableTestClock(DateTimeOffset.UnixEpoch);
        var claimants = new RecognitionClaimants(clock);
        claimants.Seen(Process("old"));
        clock.Advance(TimeSpan.FromSeconds(5));
        claimants.Seen(Process("new"));
        Assert.Equal(1, claimants.OutlineProcesses());

        clock.Advance(TimeSpan.FromSeconds(5));
        var live = new RecognitionClaimants(clock);
        live.Seen(Process("a"));
        live.Seen(Process("b"));
        clock.Advance(TimeSpan.FromSeconds(5));
        live.Seen(Process("a"));
        live.Seen(Process("b"));
        Assert.Equal(2, live.OutlineProcesses());
    }

    [Fact]
    public void ASilentProcess_StopsCountingAfterTheWindow()
    {
        var clock = new MutableTestClock(DateTimeOffset.UnixEpoch);
        var claimants = new RecognitionClaimants(clock);
        claimants.Seen(Process("a"));
        claimants.Seen(Process("b"));
        clock.Advance(RecognitionClaimants.Window - TimeSpan.FromSeconds(1));
        claimants.Seen(Process("a"));
        clock.Advance(TimeSpan.FromSeconds(2));

        Assert.Equal(1, claimants.OutlineProcesses());
    }

    [Fact]
    public void OnlyProcessesThatCanTakeTheChunkCount()
    {
        var claimants = new RecognitionClaimants(new MutableTestClock(DateTimeOffset.UnixEpoch));
        claimants.Seen(Process("fits"));
        claimants.Seen(Process("small", memoryMb: 400));
        var paused = Process("paused");
        paused.Paused = true;
        claimants.Seen(paused);
        var noOutlines = Process("markers");
        noOutlines.Capabilities = RecognitionKinds.Markers;
        claimants.Seen(noOutlines);

        Assert.Equal(1, claimants.OutlineProcesses(1000));
        Assert.Equal(2, claimants.OutlineProcesses(300));
    }

    [Fact]
    public void Pruning_DropsASilentProcess_AndKeepsOneThatCalledAgain()
    {
        var clock = new MutableTestClock(DateTimeOffset.UnixEpoch);
        var claimants = new RecognitionClaimants(clock);
        claimants.Seen(Process("gone"));
        claimants.Seen(Process("alive"));
        clock.Advance(RecognitionClaimants.Retention + TimeSpan.FromSeconds(1));
        claimants.Seen(Process("alive"));

        Assert.Equal(1, claimants.OutlineProcesses());
        Assert.True(claimants.Knows("alive"));
        Assert.False(claimants.Knows("gone"));
    }

    private static GpuRunner Process(string token, int memoryMb = 2048) => new()
    {
        Id = Row.Id,
        Name = Row.Name,
        KeyHash = Row.KeyHash,
        KeyPrefix = Row.KeyPrefix,
        Scope = Row.Scope,
        Capabilities = Row.Capabilities,
        MemoryBudgetMb = memoryMb,
        ClaimToken = token,
    };
}
