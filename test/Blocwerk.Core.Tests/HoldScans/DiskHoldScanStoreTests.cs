// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.HoldScans;

namespace Blocwerk.Core.Tests.HoldScans;

public sealed class DiskHoldScanStoreTests : IDisposable
{
    private readonly HoldScanTestBed bed = new();
    private readonly Guid folder = Guid.NewGuid();

    public void Dispose() => bed.Dispose();

    [Fact]
    public async Task AStoredFile_IsReadFromAnyOffset_AndListed()
    {
        await PutAsync([1, 2, 3, 4]);

        await using var read = await bed.Store.OpenReadAsync(folder, HoldScanFile.Scan, 2, default);
        var copy = new MemoryStream();
        await read!.CopyToAsync(copy);

        Assert.Equal(new byte[] { 3, 4 }, copy.ToArray());
        Assert.Equal(4, await bed.Store.SizeAsync(folder, HoldScanFile.Scan, default));
        Assert.Equal([folder], await bed.Store.ListAsync(default));
        Assert.Null(await bed.Store.SizeAsync(folder, HoldScanFile.ModelGlb, default));
        Assert.Null(await bed.Store.OpenReadAsync(Guid.NewGuid(), HoldScanFile.Scan, 0, default));
    }

    [Fact]
    public async Task Delete_RemovesTheWholeScan_AndTwiceIsFine()
    {
        await PutAsync([1]);

        await bed.Store.DeleteAsync(folder, default);
        await bed.Store.DeleteAsync(folder, default);

        Assert.False(bed.HasFolder(folder));
        Assert.Empty(await bed.Store.ListAsync(default));
    }

    [Fact]
    public async Task AFullDisk_LeavesNoHalfFile_AndWhatWasThere()
    {
        await PutAsync([7, 7]);
        var empty = Guid.NewGuid();

        await Assert.ThrowsAsync<IOException>(() => bed.Store.PutAsync(folder, HoldScanFile.Scan, new FailingStream(), default));
        await Assert.ThrowsAsync<IOException>(() => bed.Store.PutAsync(empty, HoldScanFile.Scan, new FailingStream(), default));

        Assert.Equal(2, await bed.Store.SizeAsync(folder, HoldScanFile.Scan, default));
        Assert.Equal(
            ["scan.zip"],
            Directory.EnumerateFileSystemEntries(Path.Combine(bed.Root, folder.ToString("N"))).Select(Path.GetFileName));
        Assert.False(bed.HasFolder(empty));
    }

    [Theory]
    [InlineData("../scan.zip")]
    [InlineData("..")]
    [InlineData("/etc/passwd")]
    [InlineData("scan.zip/../record.json")]
    [InlineData("record.json")]
    [InlineData("Scan.zip")]
    [InlineData("scan.zip\0.txt")]
    [InlineData("")]
    [InlineData(null)]
    public void ANameFromOutside_ThatIsNotOneOfTheFour_IsNoFile(string? name) => Assert.False(HoldScanFileNames.TryParse(name, out _));

    [Fact]
    public void TheFourNames_AreRead()
    {
        foreach (var name in new[] { "scan.zip", "model.usdz", "model.glb", "preview.jpg" })
        {
            Assert.True(HoldScanFileNames.TryParse(name, out var file));
            Assert.Equal(name, HoldScanFileNames.NameOf(file));
        }
    }

    [Fact]
    public async Task AFileThatIsNoScanFile_IsRefused_AndNothingIsWritten()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => bed.Store.PutAsync(folder, (HoldScanFile)99, new MemoryStream([1]), default));

        Assert.False(bed.HasFolder(folder));
    }

    private Task PutAsync(byte[] bytes) => bed.Store.PutAsync(folder, HoldScanFile.Scan, new MemoryStream(bytes), default);
}
