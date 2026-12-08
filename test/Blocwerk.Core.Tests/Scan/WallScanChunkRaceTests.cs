// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>
/// Chunks under pressure: a chunk the free-disk margin does not leave room for is refused before a byte is written, and
/// two clients sending the same file (a relaunched app beside its old background task) end with one whole, right file.
/// </summary>
public class WallScanChunkRaceTests
{
    private const string Video = "video/seg0-000.mov";

    private const long Gib = 1024L * 1024 * 1024;

    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task AChunkTheDiskMarginHasNoRoomFor_IsRefused_AndWritesNothing()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files) = await BeginAsync(s, h);
        var video = files[Video];
        await ChunkAsync(s, h, scanId, video, 0, 1000);
        s.Service.FreeSpace = () => (10 * Gib) + 999;

        var refused = await Assert.ThrowsAsync<ScanUploadException>(() => ChunkAsync(s, h, scanId, video, 1000, 2000));

        Assert.Equal(ScanUploadException.Conflict, refused.StatusCode);
        Assert.Contains("enough free space", refused.Message, StringComparison.Ordinal);
        Assert.Equal(1000, (await s.Service.GetFileAsync(h.WallId, scanId, Video, None)).ReceivedBytes);
        Assert.Equal(1000, new FileInfo(s.Storage.PartPath(scanId, Video)).Length);

        s.Service.FreeSpace = () => long.MaxValue / 2;
        var last = await ChunkAsync(s, h, scanId, video, 1000, video.Length);
        Assert.Equal(ScanFileProgress.Received, last.Status);
    }

    [Fact]
    public async Task TwoClientsSendingTheSameFile_EndWithOneWholeRightFile()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files) = await BeginAsync(s, h);
        var video = files[Video];
        var half = video.Length / 2;

        var first = await Task.WhenAll(
            Task.Run(() => ChunkAsync(s, h, scanId, video, 0, half)),
            Task.Run(() => ChunkAsync(s, h, scanId, video, 0, half)));
        var second = await Task.WhenAll(
            Task.Run(() => Settle(ChunkAsync(s, h, scanId, video, half, video.Length))),
            Task.Run(() => Settle(ChunkAsync(s, h, scanId, video, 0, half))),
            Task.Run(() => Settle(ChunkAsync(s, h, scanId, video, half, video.Length))));

        Assert.All(first, p => Assert.Equal(half, p.ReceivedBytes));
        Assert.All(second, code => Assert.True(code is null or ScanUploadException.Conflict, $"answered {code}"));
        var held = await s.Service.GetFileAsync(h.WallId, scanId, Video, None);
        Assert.Equal((ScanFileProgress.Received, (long)video.Length), (held.Status, held.ReceivedBytes));
        Assert.Equal(video, await File.ReadAllBytesAsync(s.Storage.FilePath(scanId, Video)));
        Assert.False(File.Exists(s.Storage.PartPath(scanId, Video)));
    }

    /// <summary>Null when the chunk was taken or answered, else the status code it was refused with.</summary>
    private static async Task<int?> Settle(Task<ScanFileProgress> chunk)
    {
        try
        {
            await chunk;
            return null;
        }
        catch (ScanUploadException ex)
        {
            return ex.StatusCode;
        }
    }

    private static async Task<(Guid ScanId, Dictionary<string, byte[]> Files)> BeginAsync(ScanScenario s, WallTestHarness h)
    {
        await s.SeedScanWallAsync();
        var (manifest, files) = ScanPackageBuilder.Build(h.WallId);
        return ((await s.Service.BeginAsync(h.WallId, manifest, None)).ScanId, files);
    }

    private static Task<ScanFileProgress> ChunkAsync(ScanScenario s, WallTestHarness h, Guid scanId, byte[] file, long start, long end) =>
        s.Service.PutChunkAsync(
            h.WallId, scanId, Video, new ScanChunk(start, end - 1, file.Length), ScanPackageBuilder.Sha(file[(int)start..(int)end]),
            end - start, new MemoryStream(file[(int)start..(int)end]), None);
}
