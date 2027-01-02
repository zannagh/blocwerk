// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldScans;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.HoldScans;

/// <summary>Hold scans when an account is erased or two are joined. The PostgreSQL ones run the same on the real server.</summary>
public sealed class HoldScanAccountTests
{
    [Fact]
    public async Task AnErasedAccount_LeavesNoRowAndNoFile()
    {
        using var bed = new HoldScanTestBed();
        await ErasureAsync(bed);
    }

    [PostgresFact]
    public async Task AnErasedAccount_LeavesNoRowAndNoFile_OnPostgres()
    {
        using var database = PostgresTestDatabase.Create();
        using var bed = new HoldScanTestBed(database);
        await ErasureAsync(bed);
    }

    [Fact]
    public async Task AJoinedAccountsScans_Follow_AndTheRecordNamesTheNewOwner()
    {
        using var bed = new HoldScanTestBed();
        await MergeAsync(bed);
    }

    [PostgresFact]
    public async Task AJoinedAccountsScans_Follow_OnPostgres()
    {
        using var database = PostgresTestDatabase.Create();
        using var bed = new HoldScanTestBed(database);
        await MergeAsync(bed);
    }

    private static async Task ErasureAsync(HoldScanTestBed bed)
    {
        await bed.Harness.SeedWallAsync();
        var leaver = await bed.AddUserAsync("leaver");
        var other = await bed.AddUserAsync("stays");
        var complete = await bed.SeedAsync(leaver.Id);
        var uploading = await bed.SeedAsync(leaver.Id, status: HoldScanStatus.Uploading);
        var kept = await bed.SeedAsync(other.Id);
        await AllowAsync(bed, leaver.Id, 1);
        await AllowAsync(bed, other.Id, 2);
        bed.Harness.ActingUser = leaver;
        var service = new AccountDeletionService(
            bed.Harness.DbContextFactory,
            bed.Harness.BetaStorage,
            bed.Harness.CurrentUser,
            NullLogger<AccountDeletionService>.Instance,
            holdScans: bed.Remover);

        Assert.True(await service.DeleteAsync(leaver.Id));

        Assert.Equal(kept.Id, Assert.Single(await bed.RowsAsync()).Id);
        Assert.False(bed.HasFolder(complete.Folder!.Value));
        Assert.False(bed.HasFolder(uploading.Folder!.Value));
        Assert.True(bed.HasFolder(kept.Folder!.Value));
        await using var db = bed.Harness.CreateContext();
        Assert.Equal(other.Id, Assert.Single(await db.HoldScanAllowances.ToListAsync()).UserId);
    }

    private static async Task MergeAsync(HoldScanTestBed bed)
    {
        await bed.Harness.SeedWallAsync();
        var source = await bed.AddUserAsync("source");
        var target = await bed.AddUserAsync("target");
        var plain = await bed.SeedAsync(source.Id);
        var both = Guid.NewGuid();
        var lesser = await bed.SeedAsync(source.Id, both, HoldScanStatus.Uploading);
        var fuller = await bed.SeedAsync(target.Id, both);
        var other = Guid.NewGuid();
        var better = await bed.SeedAsync(source.Id, other);
        var worse = await bed.SeedAsync(target.Id, other, HoldScanStatus.Uploading);
        await AllowAsync(bed, source.Id, 20);
        await AllowAsync(bed, target.Id, 10);
        var service = new AccountMergeService(
            bed.Harness.DbContextFactory, NullLogger<AccountMergeService>.Instance, holdScans: bed.Remover);

        await service.MergeUsersAsync(source.Id, target.Id);

        var rows = await bed.RowsAsync();
        Assert.All(rows, row => Assert.Equal(target.Id, row.UserId));
        var live = rows.Where(r => r.Status != HoldScanStatus.Deleted);
        Assert.Equal(new[] { plain.Folder, fuller.Folder, better.Folder }.Order(), live.Select(r => r.Folder).Order());
        Assert.False(bed.HasFolder(lesser.Folder!.Value));
        Assert.False(bed.HasFolder(worse.Folder!.Value));
        Assert.Equal(target.Id, (await HoldScanRecords.ReadAsync(bed.Store, plain.Folder!.Value, default))!.UserId);
        await using var db = bed.Harness.CreateContext();
        var allowance = Assert.Single(await db.HoldScanAllowances.ToListAsync());
        Assert.Equal((target.Id, 20L), (allowance.UserId, allowance.Bytes));
    }

    private static async Task AllowAsync(HoldScanTestBed bed, Guid userId, long bytes)
    {
        await using var db = bed.Harness.CreateContext();
        db.HoldScanAllowances.Add(new HoldScanAllowance { UserId = userId, Bytes = bytes });
        await db.SaveChangesAsync();
    }
}
