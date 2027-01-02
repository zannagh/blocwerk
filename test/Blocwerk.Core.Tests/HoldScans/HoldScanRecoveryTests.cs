// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Entities;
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
            bed.Harness.DbContextFactory, bed.Harness.CurrentUser, bed.RemoverOver(new HookedStore(bed.Store, _ => throw new IOException("Read-only file system."))));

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
    public async Task ARecordOfNobodyHere_OrUnreadable_BringsNothing_AndStaysOnDisk()
    {
        var gone = await bed.AddUserAsync("gone");
        var owner = await bed.AddUserAsync("owner-of-scan");
        var ofGone = await bed.SeedAsync(gone.Id);
        var broken = await bed.SeedAsync(owner.Id);
        await ForgetRowsAsync();
        await using (var db = bed.Harness.CreateContext())
        {
            await db.Users.Where(u => u.Id == gone.Id).ExecuteDeleteAsync();
        }

        File.WriteAllText(FileOf(broken, "record.json"), "{ not json");

        Assert.Equal(0, await bed.Recovery.RunAsync(default));

        Assert.Empty(await bed.RowsAsync());
        Assert.All([ofGone, broken], scan => Assert.True(bed.HasFolder(scan.Folder!.Value)));
    }

    [Theory]
    [InlineData("cut")]
    [InlineData("changed")]
    [InlineData("missing")]
    [InlineData("total")]
    [InlineData("negative")]
    [InlineData("stranger")]
    public async Task ARestoredScan_WhoseFilesAreNotWhatItsRecordSays_IsBroken_NeverComplete(string damage)
    {
        var owner = await bed.AddUserAsync("owner-of-scan");
        var scan = await bed.SeedAsync(owner.Id);
        await ForgetRowsAsync();
        Damage(scan, damage);

        await bed.Recovery.RunAsync(default);
        await bed.Recovery.RunAsync(default);

        var row = Assert.Single(await bed.RowsAsync());
        Assert.Equal((HoldScanStatus.Broken, scan.Folder), (row.Status, row.Folder));
        Assert.Null(row.Sha256);
        Assert.True(row.Bytes >= 0);
        Assert.True(File.Exists(FileOf(scan, "record.json")));
    }

    [Fact]
    public async Task RestoredFiles_OfADeletedScan_OrAnErasedAccount_AreRemoved()
    {
        var erased = await bed.AddUserAsync("erased");
        var owner = await bed.AddUserAsync("owner-of-scan");
        var ofErased = await bed.SeedAsync(erased.Id);
        var deleted = await bed.SeedAsync(owner.Id);
        var other = await bed.SeedAsync(owner.Id);
        await ForgetRowsAsync();
        await using (var db = bed.Harness.CreateContext())
        {
            db.HoldScans.Add(new HoldScan
            {
                UserId = owner.Id,
                Id = deleted.Id,
                Folder = null,
                Status = HoldScanStatus.Deleted,
                DeletedAt = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync();
            await db.Users.Where(u => u.Id == erased.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.DeletedAt, DateTimeOffset.UtcNow));
        }

        Assert.Equal(1, await bed.Recovery.RunAsync(default));

        Assert.False(bed.HasFolder(ofErased.Folder!.Value));
        Assert.False(bed.HasFolder(deleted.Folder!.Value));
        Assert.True(bed.HasFolder(other.Folder!.Value));
    }

    [Fact]
    public async Task AScanSentAgainAfterItsDeletion_SurvivesARestoreOfTheOlderRow()
    {
        var owner = await bed.AddUserAsync("owner-of-scan");
        var first = await bed.SeedAsync(owner.Id);
        bed.Harness.ActingUser = owner;
        await bed.Service().DeleteAsync(first.Id);
        var backup = Assert.Single(await bed.RowsAsync());
        await ForgetRowsAsync();
        var again = await bed.SeedAsync(owner.Id, first.Id, completedAt: DateTimeOffset.UtcNow.AddMinutes(1));
        await ForgetRowsAsync();
        await using (var db = bed.Harness.CreateContext())
        {
            db.HoldScans.Add(backup);
            await db.SaveChangesAsync();
        }

        Assert.Equal(1, await bed.Recovery.RunAsync(default));

        var row = Assert.Single(await bed.RowsAsync());
        Assert.Equal((HoldScanStatus.Complete, again.Folder, null), (row.Status, row.Folder, row.DeletedAt));
        Assert.True(File.Exists(FileOf(again, "scan.zip")));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task WithoutADateOnBothSides_RestoredFilesOfADeletedScanStay(bool rowDated, bool recordDated)
    {
        var owner = await bed.AddUserAsync("owner-of-scan");
        var scan = await bed.SeedAsync(owner.Id);
        await ForgetRowsAsync();
        if (!recordDated)
        {
            var record = FileOf(scan, "record.json");
            var completed = JsonNode.Parse(File.ReadAllText(record))!;
            completed["completedAt"] = null;
            File.WriteAllText(record, completed.ToJsonString());
        }

        await using (var db = bed.Harness.CreateContext())
        {
            db.HoldScans.Add(new HoldScan
            {
                UserId = owner.Id,
                Id = scan.Id,
                Folder = null,
                Status = HoldScanStatus.Deleted,
                DeletedAt = rowDated ? DateTimeOffset.UtcNow : null,
            });
            await db.SaveChangesAsync();
        }

        Assert.Equal(0, await bed.Recovery.RunAsync(default));

        Assert.True(bed.HasFolder(scan.Folder!.Value));
    }

    [Fact]
    public async Task SwitchedOff_NothingIsRestoredOrRemoved_ButADeletionOnRecordIsFinished()
    {
        using var off = new HoldScanTestBed(enabled: false);
        var owner = await off.AddUserAsync("owner-of-scan");
        var lost = await off.SeedAsync(owner.Id);
        var pending = await off.SeedAsync(owner.Id);
        await using (var db = off.Harness.CreateContext())
        {
            await db.HoldScans.Where(s => s.Id == lost.Id).ExecuteDeleteAsync();
            await db.HoldScans.Where(s => s.Id == pending.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, HoldScanStatus.Deleted));
        }

        Assert.Equal(0, await off.Recovery.RunAsync(default));
        await off.Remover.FinishAsync(null, default);

        Assert.Equal(pending.Id, Assert.Single(await off.RowsAsync()).Id);
        Assert.False(off.HasFolder(pending.Folder!.Value));
        Assert.True(off.HasFolder(lost.Folder!.Value));
    }

    private string FileOf(HoldScan scan, string name) => Path.Combine(bed.Root, scan.Folder!.Value.ToString("N"), name);

    private void Damage(HoldScan scan, string damage)
    {
        var record = FileOf(scan, "record.json");
        switch (damage)
        {
            case "cut":
                File.WriteAllBytes(FileOf(scan, "scan.zip"), [1, 2]);
                break;
            case "changed":
                File.WriteAllBytes(FileOf(scan, "model.usdz"), [8]);
                break;
            case "missing":
                File.Delete(FileOf(scan, "scan.zip"));
                break;
            case "total":
                File.WriteAllText(record, File.ReadAllText(record).Replace("\"bytes\":6", "\"bytes\":7"));
                break;
            case "negative":
                File.WriteAllText(record, File.ReadAllText(record).Replace("\"bytes\":6", "\"bytes\":-6"));
                break;
            default:
                File.WriteAllText(record, File.ReadAllText(record).Replace("\"model.usdz\"", "\"../model.usdz\""));
                break;
        }
    }

    private async Task ForgetRowsAsync()
    {
        await using var db = bed.Harness.CreateContext();
        await db.HoldScans.ExecuteDeleteAsync();
    }
}
