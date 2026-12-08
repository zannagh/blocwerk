// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>
/// Chunked upload of a large file: chunks go in where the server's bytes end, a lost answer is answered again without
/// reading, a broken chunk is cut off, the whole file's hash decides at the end, and the progress says where to go on.
/// </summary>
public class WallScanChunkTests
{
    private const string Video = "video/seg0-000.mov";

    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task ChunksInOrder_MakeTheFile_AndTheScanCanBeCommitted()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files) = await BeginAsync(s, h);
        var video = files[Video];

        Assert.Equal(ScanFileProgress.Missing, (await s.Service.GetFileAsync(h.WallId, scanId, Video, None)).Status);
        var first = await ChunkAsync(s, h, scanId, video, 0, 1500);
        Assert.Equal((ScanFileProgress.Partial, 1500L), (first.Status, first.ReceivedBytes));
        await ChunkAsync(s, h, scanId, video, 1500, 3000);
        var last = await ChunkAsync(s, h, scanId, video, 3000, video.Length);

        Assert.Equal((ScanFileProgress.Received, (long)video.Length), (last.Status, last.ReceivedBytes));
        Assert.Equal(video, await File.ReadAllBytesAsync(s.Storage.FilePath(scanId, Video)));
        await s.PutMissingAsync(await s.Service.GetAsync(h.WallId, scanId, None), files);
        Assert.Equal(ScanUploadState.Received, (await s.Service.CommitAsync(h.WallId, scanId, None)).Status);
    }

    [Fact]
    public async Task ABrokenUpload_GoesOnFromTheBytesTheServerHolds()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files) = await BeginAsync(s, h);
        var video = files[Video];
        await ChunkAsync(s, h, scanId, video, 0, 1000);

        var progress = await s.Service.GetFileAsync(h.WallId, scanId, Video, None);
        await ChunkAsync(s, h, scanId, video, progress.ReceivedBytes, video.Length);

        Assert.Equal(1000, progress.ReceivedBytes);
        Assert.Equal(video, await File.ReadAllBytesAsync(s.Storage.FilePath(scanId, Video)));
    }

    [Fact]
    public async Task AChunkSentAgain_IsAnsweredWithoutBeingRead_AGapIsRefused()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files) = await BeginAsync(s, h);
        var video = files[Video];
        await ChunkAsync(s, h, scanId, video, 0, 2000);

        var resent = new MemoryStream(video[..1000]);
        var again = await s.Service.PutChunkAsync(h.WallId, scanId, Video, new ScanChunk(0, 999, video.Length), ScanPackageBuilder.Sha(video[..1000]), 1000, resent, None);
        var gap = await Assert.ThrowsAsync<ScanUploadException>(() => ChunkAsync(s, h, scanId, video, 2500, 3000));

        Assert.Equal(2000, again.ReceivedBytes);
        Assert.Equal(0, resent.Position);
        Assert.Equal(ScanUploadException.Conflict, gap.StatusCode);
        Assert.Contains("holds 2000 bytes", gap.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AShortOrWrongChunk_IsCutOffAgain()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files) = await BeginAsync(s, h);
        var video = files[Video];
        await ChunkAsync(s, h, scanId, video, 0, 1000);

        var shortChunk = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.PutChunkAsync(
            h.WallId, scanId, Video, new ScanChunk(1000, 1999, video.Length), ScanPackageBuilder.Sha(video[1000..2000]), null,
            new MemoryStream(video[1000..1500]), None));
        var wrongHash = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.PutChunkAsync(
            h.WallId, scanId, Video, new ScanChunk(1000, 1999, video.Length), new string('0', 64), 1000, new MemoryStream(video[1000..2000]), None));

        Assert.Equal(ScanUploadException.Unprocessable, shortChunk.StatusCode);
        Assert.Equal(ScanUploadException.Unprocessable, wrongHash.StatusCode);
        Assert.Equal(1000, new FileInfo(s.Storage.PartPath(scanId, Video)).Length);
        Assert.Equal(1000, (await s.Service.GetFileAsync(h.WallId, scanId, Video, None)).ReceivedBytes);
    }

    [Fact]
    public async Task AWholeFileWithTheWrongHash_StartsAgainFromItsFirstByte()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files) = await BeginAsync(s, h);
        var changed = files[Video].ToArray();
        changed[^1] ^= 1;
        await ChunkAsync(s, h, scanId, changed, 0, 2000);

        var wrong = await Assert.ThrowsAsync<ScanUploadException>(() => ChunkAsync(s, h, scanId, changed, 2000, changed.Length));

        Assert.Equal(ScanUploadException.Unprocessable, wrong.StatusCode);
        Assert.Equal(ScanFileProgress.Missing, (await s.Service.GetFileAsync(h.WallId, scanId, Video, None)).Status);
        Assert.False(File.Exists(s.Storage.FilePath(scanId, Video)));
    }

    [Fact]
    public async Task ARangeThatIsNotTheFile_OrAChunkTooLarge_IsRefused()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files) = await BeginAsync(s, h);
        var video = files[Video];

        var sha = ScanPackageBuilder.Sha(video[..10]);
        var wrongTotal = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.PutChunkAsync(
            h.WallId, scanId, Video, new ScanChunk(0, 9, video.Length + 1), sha, 10, new MemoryStream(video[..10]), None));
        var longerBody = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.PutChunkAsync(
            h.WallId, scanId, Video, new ScanChunk(0, 9, video.Length), sha, 20, new MemoryStream(video[..20]), None));
        var noHash = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.PutChunkAsync(
            h.WallId, scanId, Video, new ScanChunk(0, 9, video.Length), null, 10, new MemoryStream(video[..10]), None));

        Assert.Equal(ScanUploadException.Unprocessable, wrongTotal.StatusCode);
        Assert.Equal(ScanUploadException.TooLarge, longerBody.StatusCode);
        Assert.Equal(ScanUploadException.BadRequest, noHash.StatusCode);
        Assert.Equal(32L * 1024 * 1024, ScanPackageLimits.MaxChunkBytes);
        Assert.Equal(512L * 1024 * 1024, ScanPackageLimits.MaxVideoFileBytes);
    }

    [Fact]
    public async Task ABeginWithAChangedFile_DropsItsChunks()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var (manifest, files) = ScanPackageBuilder.Build(h.WallId);
        var scanId = (await s.Service.BeginAsync(h.WallId, manifest, None)).ScanId;
        await ChunkAsync(s, h, scanId, files[Video], 0, 1000);
        var other = new byte[files[Video].Length];
        var changed = manifest with
        {
            Files = manifest.Files!.Select(f => f.Name == Video ? f with { Sha256 = ScanPackageBuilder.Sha(other) } : f).ToList(),
        };

        await s.Service.BeginAsync(h.WallId, changed, None);

        Assert.Equal(0, (await s.Service.GetFileAsync(h.WallId, scanId, Video, None)).ReceivedBytes);
        Assert.False(File.Exists(s.Storage.PartPath(scanId, Video)));
        Assert.False(File.Exists(s.Storage.PartShaPath(scanId, Video)));
        var restarted = await ChunkAsync(s, h, scanId, other, 0, other.Length);
        Assert.Equal(ScanFileProgress.Received, restarted.Status);
        Assert.Equal(other, await File.ReadAllBytesAsync(s.Storage.FilePath(scanId, Video)));
    }

    [Fact]
    public async Task AFailedOneRequestPut_KeepsTheChunksThatArrived()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files) = await BeginAsync(s, h);
        var video = files[Video];
        await ChunkAsync(s, h, scanId, video, 0, 2000);
        var changed = video.ToArray();
        changed[0] ^= 1;

        await Assert.ThrowsAsync<ScanUploadException>(() => s.PutAsync(scanId, Video, changed));

        Assert.Equal(2000, (await s.Service.GetFileAsync(h.WallId, scanId, Video, None)).ReceivedBytes);
        Assert.False(File.Exists(s.Storage.UploadPath(scanId, Video)));
    }

    [Fact]
    public async Task TheLastChunkSentAgainAfterThePlace_IsAnsweredWithoutBeingRead()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files) = await BeginAsync(s, h);
        var video = files[Video];
        await ChunkAsync(s, h, scanId, video, 0, video.Length);
        var body = new MemoryStream(video[3000..]);

        var again = await s.Service.PutChunkAsync(
            h.WallId, scanId, Video, new ScanChunk(3000, video.Length - 1, video.Length), ScanPackageBuilder.Sha(video[3000..]), null, body, None);

        Assert.Equal(ScanFileProgress.Received, again.Status);
        Assert.Equal(0, body.Position);
    }

    [Fact]
    public async Task AScanWhoseRawFilesAreBeingRemoved_RefusesAChunk_AndWritesNothing()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files) = await BeginAsync(s, h);
        await s.PutMissingAsync(await s.Service.GetAsync(h.WallId, scanId, None), files);
        await s.Service.CommitAsync(h.WallId, scanId, None);
        ScanRawFiles.Delete(s.Storage, scanId, DateTimeOffset.UtcNow, delete: _ => { });
        var video = files[Video];

        var chunk = await Assert.ThrowsAsync<ScanUploadException>(() => ChunkAsync(s, h, scanId, video, 0, 1000));
        var progress = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.GetFileAsync(h.WallId, scanId, Video, None));

        Assert.Equal((ScanUploadException.Conflict, ScanUploadException.Conflict), (chunk.StatusCode, progress.StatusCode));
        Assert.False(File.Exists(s.Storage.PartPath(scanId, Video)));
    }

    [Fact]
    public async Task AWholePartNotPlacedYet_IsLeftByTheProgress_AndCheckedAndPlacedByTheNextChunk()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files) = await BeginAsync(s, h);
        var video = files[Video];
        await ChunkAsync(s, h, scanId, video, 0, 1000);
        await File.WriteAllBytesAsync(s.Storage.PartPath(scanId, Video), video);  // as if the last chunk's request ended after writing

        var progress = await s.Service.GetFileAsync(h.WallId, scanId, Video, None);
        Assert.Equal((ScanFileProgress.Partial, (long)video.Length), (progress.Status, progress.ReceivedBytes));
        Assert.True(File.Exists(s.Storage.PartPath(scanId, Video)));

        var tail = await ChunkAsync(s, h, scanId, video, video.Length - 1, video.Length);

        Assert.Equal(ScanFileProgress.Received, tail.Status);
        Assert.Equal(video, await File.ReadAllBytesAsync(s.Storage.FilePath(scanId, Video)));
    }

    [Fact]
    public async Task AWholeFileAfterSomeChunks_StillWorks_AndACommittedScanAnswersReceived()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files) = await BeginAsync(s, h);
        await ChunkAsync(s, h, scanId, files[Video], 0, 1000);

        await s.PutMissingAsync(await s.Service.GetAsync(h.WallId, scanId, None), files);
        await s.Service.CommitAsync(h.WallId, scanId, None);

        var after = await s.Service.GetFileAsync(h.WallId, scanId, Video, None);
        var chunk = await ChunkAsync(s, h, scanId, files[Video], 0, 1000);
        Assert.Equal((ScanFileProgress.Received, (long)files[Video].Length), (after.Status, after.ReceivedBytes));
        Assert.Equal(ScanFileProgress.Received, chunk.Status);
        Assert.Equal(files[Video], await File.ReadAllBytesAsync(s.Storage.FilePath(scanId, Video)));
    }

    [Theory]
    [InlineData("bytes 0-99/100", true)]
    [InlineData("bytes 100-199/1000", true)]
    [InlineData("bytes 0-100/100", false)]
    [InlineData("bytes 10-9/100", false)]
    [InlineData("bytes */100", false)]
    [InlineData("items 0-9/100", false)]
    [InlineData(null, false)]
    public void AContentRange_IsReadOnlyWhenWhole(string? header, bool valid)
    {
        Assert.Equal(valid, ScanChunk.TryParse(header, out _));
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
