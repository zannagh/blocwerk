// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>
/// Packs of small files: placed with the same checks as one-file uploads, files held already read past, a file that does
/// not match named while the others stay, a bad index refused before anything is kept.
/// </summary>
public class WallScanPackTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task APackOfTheSmallFiles_PlacesThemAll_AndTheScanCommits()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files, small) = await BeginAsync(s, h);

        var result = await PutAsync(s, h, scanId, ScanPackBytes.Build(small, files));

        Assert.Equal(small, result.Received);
        foreach (var name in small)
        {
            Assert.Equal(files[name], await File.ReadAllBytesAsync(s.Storage.FilePath(scanId, name)));
        }

        var state = await s.Service.GetAsync(h.WallId, scanId, None);
        Assert.DoesNotContain(state.Missing, small.Contains);
        await s.PutMissingAsync(state, files);
        Assert.Equal(ScanUploadState.Received, (await s.Service.CommitAsync(h.WallId, scanId, None)).Status);
        Assert.Empty(Directory.EnumerateFiles(s.Storage.Folder(scanId), "*.pack-*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task FilesHeldAlready_AreReadPast_AndStillAnswered()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files, small) = await BeginAsync(s, h);
        await s.PutAsync(scanId, small[1], files[small[1]]);

        var result = await PutAsync(s, h, scanId, ScanPackBytes.Build(small, files));

        Assert.Equal(small.OrderBy(n => n), result.Received.OrderBy(n => n));
    }

    [Fact]
    public async Task AFileThatDoesNotMatch_IsNamed_AndTheOthersStay()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files, small) = await BeginAsync(s, h);
        var sent = files.ToDictionary(f => f.Key, f => f.Value.ToArray());
        sent[small[0]][0] ^= 1;
        var pack = ScanPackBytes.Build(
            small.Select(n => new ScanPackEntry(n, Offset(small, files, n), files[n].Length, ScanPackageBuilder.Sha(files[n]))).ToList(),
            small.Select(n => sent[n]));

        var wrong = await Assert.ThrowsAsync<ScanUploadException>(() => PutAsync(s, h, scanId, pack));

        Assert.Equal(ScanUploadException.Unprocessable, wrong.StatusCode);
        Assert.Contains(wrong.Problems, p => p.StartsWith(small[0], StringComparison.Ordinal));
        Assert.False(File.Exists(s.Storage.FilePath(scanId, small[0])));
        Assert.Equal(files[small[1]], await File.ReadAllBytesAsync(s.Storage.FilePath(scanId, small[1])));
    }

    [Theory]
    [InlineData("gap")]
    [InlineData("size")]
    [InlineData("hash")]
    [InlineData("twice")]
    public async Task ABadIndex_IsRefused_BeforeAnythingIsKept(string fault)
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files, small) = await BeginAsync(s, h);
        var names = fault == "twice" ? [small[0], .. small] : small;
        var pack = ScanPackBytes.Build(names, files, e => fault switch
        {
            "gap" when e.Name == small[1] => e with { Offset = e.Offset + 1 },
            "size" when e.Name == small[1] => e with { Bytes = e.Bytes + 1 },
            "hash" when e.Name == small[1] => e with { Sha256 = new string('0', 64) },
            _ => e,
        });

        var refused = await Assert.ThrowsAsync<ScanUploadException>(() => PutAsync(s, h, scanId, pack));

        Assert.Equal(ScanUploadException.BadRequest, refused.StatusCode);
        Assert.All(small, n => Assert.False(File.Exists(s.Storage.FilePath(scanId, n))));
    }

    [Fact]
    public async Task AFileNotInTheScan_ABodyOfAnotherLengthWithOrWithoutItsLength_OrACutOffBody_AreRefused()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files, small) = await BeginAsync(s, h);
        var good = ScanPackBytes.Build(small, files);

        var unknown = await Assert.ThrowsAsync<ScanUploadException>(() => PutAsync(
            s, h, scanId, ScanPackBytes.Build([new ScanPackEntry("depth/x999999.png", 0, 3, new string('a', 64))], [[1, 2, 3]])));
        var longer = await Assert.ThrowsAsync<ScanUploadException>(() =>
            s.Service.PutPackAsync(h.WallId, scanId, good.Length + 5, new MemoryStream(good), None));
        var cut = await Assert.ThrowsAsync<ScanUploadException>(() =>
            s.Service.PutPackAsync(h.WallId, scanId, null, new MemoryStream(good[..^10]), None));

        var trailing = await Assert.ThrowsAsync<ScanUploadException>(() =>
            s.Service.PutPackAsync(h.WallId, scanId, null, new MemoryStream([.. good, 1, 2, 3]), None));

        Assert.Equal(ScanUploadException.BadRequest, unknown.StatusCode);
        Assert.Contains(unknown.Problems, p => p.StartsWith("depth/x999999.png", StringComparison.Ordinal));
        Assert.Equal(ScanUploadException.BadRequest, longer.StatusCode);
        Assert.Equal(ScanUploadException.BadRequest, trailing.StatusCode);
        Assert.Equal(ScanUploadException.Unprocessable, cut.StatusCode);
        Assert.Empty(Directory.EnumerateFiles(s.Storage.Folder(scanId), "*.pack-*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ABodyTooShortForItsIndex_Is400()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files, small) = await BeginAsync(s, h);
        var good = ScanPackBytes.Build(small, files);

        var noHead = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.PutPackAsync(h.WallId, scanId, 4, new MemoryStream(good[..4]), None));
        var cutIndex = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.PutPackAsync(h.WallId, scanId, 20, new MemoryStream(good[..20]), None));

        Assert.Equal(ScanUploadException.BadRequest, noHead.StatusCode);
        Assert.Equal(ScanUploadException.BadRequest, cutIndex.StatusCode);
    }

    [Fact]
    public async Task AFileGivenUpInChunks_LosesItsChunksWhenAPackBringsIt()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files, small) = await BeginAsync(s, h);
        var name = small[0];
        await s.Service.PutChunkAsync(
            h.WallId, scanId, name, new ScanChunk(0, 99, files[name].Length), ScanPackageBuilder.Sha(files[name][..100]), 100,
            new MemoryStream(files[name][..100]), None);
        Assert.True(File.Exists(s.Storage.PartPath(scanId, name)));

        await PutAsync(s, h, scanId, ScanPackBytes.Build(small, files));

        Assert.False(File.Exists(s.Storage.PartPath(scanId, name)));
        Assert.False(File.Exists(s.Storage.PartShaPath(scanId, name)));
        Assert.Equal(files[name], await File.ReadAllBytesAsync(s.Storage.FilePath(scanId, name)));
    }

    [Fact]
    public async Task APackSentAgainAfterTheCommit_IsAnsweredFromTheFolder_AndTheBeginSaysHowLargeAPackMayBe()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        var (scanId, files, small) = await BeginAsync(s, h);
        Assert.Equal(64L * 1024 * 1024, (await s.Service.GetAsync(h.WallId, scanId, None)).MaxPackBytes);
        await s.PutMissingAsync(await s.Service.GetAsync(h.WallId, scanId, None), files);
        await s.Service.CommitAsync(h.WallId, scanId, None);
        var pack = ScanPackBytes.Build(small, files);

        var again = await PutAsync(s, h, scanId, pack);
        ScanRawFiles.Delete(s.Storage, scanId, DateTimeOffset.UtcNow, delete: _ => { });
        var removing = await Assert.ThrowsAsync<ScanUploadException>(() => PutAsync(s, h, scanId, pack));

        Assert.Equal(small, again.Received);
        Assert.Equal(ScanUploadException.Conflict, removing.StatusCode);
    }

    private static async Task<(Guid ScanId, Dictionary<string, byte[]> Files, List<string> Small)> BeginAsync(ScanScenario s, WallTestHarness h)
    {
        await s.SeedScanWallAsync();
        var (manifest, files) = ScanPackageBuilder.Build(h.WallId);
        var begun = await s.Service.BeginAsync(h.WallId, manifest, None);
        var small = begun.Missing.Where(n => n.StartsWith("depth/", StringComparison.Ordinal) || n.StartsWith("confidence/", StringComparison.Ordinal)).ToList();
        return (begun.ScanId, files, small);
    }

    private static Task<ScanPackResult> PutAsync(ScanScenario s, WallTestHarness h, Guid scanId, byte[] pack) =>
        s.Service.PutPackAsync(h.WallId, scanId, pack.Length, new MemoryStream(pack), None);

    private static long Offset(List<string> names, Dictionary<string, byte[]> files, string name) =>
        names.TakeWhile(n => n != name).Sum(n => (long)files[n].Length);
}
