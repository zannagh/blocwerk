// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldScans;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.HoldScans;

public sealed class HoldScanRecoveryTests : IDisposable
{
    private readonly HoldScanTestBed bed = new();

    public void Dispose() => bed.Dispose();

    [Fact]
    public async Task ARowTheDatabaseLacks_ComesBackFromItsRecord_Once()
    {
        var owner = await bed.AddUserAsync("owner-of-scan");
        var scan = await bed.SeedAsync(owner.Id);
        await ForgetRowsAsync();

        Assert.Equal(1, await bed.Recovery.RunAsync(default));
        Assert.Equal(0, await bed.Recovery.RunAsync(default));

        var row = Assert.Single(await bed.RowsAsync());
        Assert.Equal((scan.UserId, scan.Id, scan.Folder, HoldScanStatus.Complete), (row.UserId, row.Id, row.Folder, row.Status));
        Assert.Equal(
            (scan.Name, scan.Way, scan.Bytes, scan.CreatedAt, scan.CompletedAt),
            (row.Name, row.Way, row.Bytes, row.CreatedAt, row.CompletedAt));
        Assert.Equal(scan.Sha256, row.Sha256);
        Assert.Equal(scan.ModelSha256, row.ModelSha256);
        Assert.Null(row.PreviewSha256);
    }

    [Fact]
    public async Task ADeletedScan_DoesNotComeBack()
    {
        var owner = await bed.AddUserAsync("owner-of-scan");
        var scan = await bed.SeedAsync(owner.Id);
        bed.Harness.ActingUser = owner;
        await bed.Service().DeleteAsync(scan.Id);
        await ForgetRowsAsync();

        Assert.Equal(0, await bed.Recovery.RunAsync(default));

        Assert.Empty(await bed.RowsAsync());
    }

    [Fact]
    public async Task ADeletionThatCouldNotRemoveTheFiles_IsFinishedLater_AndNothingComesBack()
    {
        var owner = await bed.AddUserAsync("owner-of-scan");
        var scan = await bed.SeedAsync(owner.Id);
        bed.Harness.ActingUser = owner;
        var stuck = new HoldScanService(
            bed.Harness.DbContextFactory, bed.Harness.CurrentUser, bed.RemoverOver(new UndeletableStore(bed.Store)));

        Assert.True(await stuck.DeleteAsync(scan.Id));
        Assert.True(bed.HasFolder(scan.Folder!.Value));
        Assert.Equal(0, await bed.Recovery.RunAsync(default));

        // What the daily upkeep does first.
        await bed.Remover.FinishAsync(null, default);

        var row = Assert.Single(await bed.RowsAsync());
        Assert.Equal((HoldScanStatus.Deleted, null), (row.Status, row.Folder));
        Assert.False(bed.HasFolder(scan.Folder!.Value));
    }

    [Fact]
    public async Task ARecordOfNobodyHere_OrWithoutItsScan_OrUnreadable_BringsNothing_AndStaysOnDisk()
    {
        var gone = await bed.AddUserAsync("gone");
        var erased = await bed.AddUserAsync("erased");
        var owner = await bed.AddUserAsync("owner-of-scan");
        var ofGone = await bed.SeedAsync(gone.Id);
        var ofErased = await bed.SeedAsync(erased.Id);
        var noZip = await bed.SeedAsync(owner.Id);
        var broken = await bed.SeedAsync(owner.Id);
        await ForgetRowsAsync();
        await using (var db = bed.Harness.CreateContext())
        {
            await db.Users.Where(u => u.Id == gone.Id).ExecuteDeleteAsync();
            await db.Users.Where(u => u.Id == erased.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.DeletedAt, DateTimeOffset.UtcNow));
        }

        File.Delete(Path.Combine(bed.Root, noZip.Folder!.Value.ToString("N"), "scan.zip"));
        File.WriteAllText(Path.Combine(bed.Root, broken.Folder!.Value.ToString("N"), "record.json"), "{ not json");

        Assert.Equal(0, await bed.Recovery.RunAsync(default));

        Assert.Empty(await bed.RowsAsync());
        Assert.All([ofGone, ofErased, noZip, broken], scan => Assert.True(bed.HasFolder(scan.Folder!.Value)));
    }

    private async Task ForgetRowsAsync()
    {
        await using var db = bed.Harness.CreateContext();
        await db.HoldScans.ExecuteDeleteAsync();
    }
}
