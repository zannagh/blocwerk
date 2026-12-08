// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Capture.Scan;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>
/// A pack beside a chunked upload of one of its files: the pack leaves that file to the upload that holds it (never
/// touching its <c>.part</c>), places the others, and the upload then finishes the file.
/// </summary>
public class WallScanPackRaceTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task APack_LeavesAFileAChunkIsWriting_ToThatChunk()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var (manifest, files) = ScanPackageBuilder.Build(h.WallId);
        var begun = await s.Service.BeginAsync(h.WallId, manifest, None);
        var scanId = begun.ScanId;
        var small = begun.Missing.Where(n => n.StartsWith("depth/", StringComparison.Ordinal)).ToList();
        var busy = small[0];
        var body = new HeldBodyStream(files[busy]);
        var chunk = Task.Run(() => s.Service.PutChunkAsync(
            h.WallId, scanId, busy, new ScanChunk(0, files[busy].Length - 1, files[busy].Length), ScanPackageBuilder.Sha(files[busy]),
            files[busy].Length, body, None));
        await WaitUntilAsync(() => WallScanService.FilesBusy(scanId));

        var pack = await s.Service.PutPackAsync(h.WallId, scanId, null, new MemoryStream(ScanPackBytes.Build(small, files)), None);
        body.Release();
        var finished = await chunk;

        Assert.DoesNotContain(busy, pack.Received);
        Assert.Equal(small.Skip(1), pack.Received);
        Assert.Equal(ScanFileProgress.Received, finished.Status);
        Assert.All(small, n => Assert.Equal(files[n], File.ReadAllBytes(s.Storage.FilePath(scanId, n))));
    }

    [Fact]
    public async Task TryRun_NeverWaits_AndRunsOnlyAFreeKey()
    {
        var locks = new KeyedAsyncLocks<string>();
        var held = new TaskCompletionSource();
        var holder = locks.RunAsync("a", async () => await held.Task.ContinueWith(_ => 0), None);

        var busy = await locks.TryRunAsync("a", () => Task.CompletedTask);
        var ran = false;
        var free = await locks.TryRunAsync("b", () =>
        {
            ran = true;
            return Task.CompletedTask;
        });
        held.SetResult();
        await holder;

        Assert.False(busy);
        Assert.True(free && ran);
        Assert.False(locks.Any(_ => true));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }
}
