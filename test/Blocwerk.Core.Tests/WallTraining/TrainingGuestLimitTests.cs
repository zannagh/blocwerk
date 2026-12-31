// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>How many bytes visitors can make the server keep.</summary>
public sealed class TrainingGuestLimitTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AGuestsVersion_FitsBothTotals_OrIsRefused(bool everybodys)
    {
        using var s = await SeedAsync();
        var visitor = new FakeTrainingVisitor();
        var id = await ReadyAsync(s, visitor);
        var stored = await StoredBytesAsync(id);
        if (everybodys)
        {
            s.Settings.Training.TotalQuotaBytes = stored + 1;
        }
        else
        {
            s.Settings.Training.GuestTotalQuotaBytes = stored + 1;
        }

        var bundles = s.Bundles(s.GuestGate(visitor));
        var full = everybodys ? TrainingQuota.TotalFull : TrainingQuota.GuestTotalFull;
        Assert.Equal(full, (await bundles.CheckAsync(id))!.NoRoom);
        var refused = await Assert.ThrowsAsync<TrainingRefusedException>(async () => await bundles.ConfirmAsync(id, await StampAsync(id)));

        Assert.Equal(full, refused.Message);
        Assert.Equal(stored, await StoredBytesAsync(id));
    }

    [Fact]
    public async Task ConfirmingAgain_ReplacesTheVersionNobodyDecidedOn()
    {
        using var s = await SeedAsync();
        var visitor = new FakeTrainingVisitor();
        var id = await ReadyAsync(s, visitor);
        var bundles = s.Bundles(s.GuestGate(visitor));
        var photoOnly = await StoredBytesAsync(id);
        await bundles.ConfirmAsync(id, await StampAsync(id));
        var files = s.StoredFiles();
        for (var i = 0; i < 3; i++)
        {
            Assert.True(await bundles.EditAgainAsync(id));
            await bundles.ConfirmAsync(id, await StampAsync(id));
        }

        Assert.Equal(files, s.StoredFiles());
        await using var db = h.CreateContext();
        var versions = await db.TrainingBundles.OrderBy(b => b.Version).ToListAsync();
        Assert.Equal([1, 2, 3, 4], versions.Select(v => v.Version));
        Assert.Equal(versions[^1].SizeBytes + photoOnly, await StoredBytesAsync(id));
        Assert.All(versions[..^1], v => Assert.Equal((string.Empty, 0L), (v.File, v.SizeBytes)));
        s.ActAs(s.Admin);
        Assert.False(await new TrainingReviewService(h.DbContextFactory, s.Gate(), s.Store, new TrainingReviewCache(), NullLogger<TrainingReviewService>.Instance).ApproveAsync(versions[0].Id));
    }

    [Fact]
    public async Task AllGuestsTogether_HaveTheirOwnTotal_ThatAccountsDoNotFeel()
    {
        using var s = await SeedAsync();
        await s.GuestProjects(new FakeTrainingVisitor()).CreateAsync(DrawnPhoto.Jpeg());
        s.Settings.Training.GuestTotalQuotaBytes = 1;

        var refused = await Assert.ThrowsAsync<TrainingRefusedException>(
            () => s.GuestProjects(new FakeTrainingVisitor()).CreateAsync(DrawnPhoto.Jpeg(2)));

        Assert.Equal(TrainingQuota.GuestTotalFull, refused.Message);
        await s.Projects().CreateAsync(DrawnPhoto.Jpeg(3));
        s.ActAs(s.Admin);
        var total = await s.Access().TotalAsync();
        Assert.True(total.GuestBytes > 0 && total.GuestBytes < total.Bytes);
    }

    [Fact]
    public async Task OneGuest_HoldsAtMost500MB()
    {
        using var s = await SeedAsync();
        var visitor = new FakeTrainingVisitor();
        var id = await s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg());
        await using (var db = h.CreateContext())
        {
            await db.TrainingProjects.Where(p => p.Id == id)
                .ExecuteUpdateAsync(u => u.SetProperty(p => p.StoredBytes, TrainingSettings.GuestQuotaBytes));
        }

        await Assert.ThrowsAsync<TrainingRefusedException>(() => s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg(2)));
        Assert.Equal(TrainingSettings.GuestQuotaBytes, (await s.GuestProjects(visitor).UsageAsync()).MaxBytes);
    }

    [Theory]
    [InlineData("", false, false)]
    [InlineData("10.0.0.2", false, true)]
    [InlineData("0.0.0.0/0", false, false)]
    [InlineData("", true, true)]
    public void GuestsUpload_OnlyWhereTheAddressCanBeBelieved(string proxy, bool allowUntrusted, bool may)
    {
        string[] proxies = proxy.Length == 0 ? [] : [proxy];

        Assert.Equal(may, PublicWallsSettings.AddressIsBelievable(allowUntrusted, proxies));
    }

    [Fact]
    public async Task WhereItCannot_AGuestIsAskedToSignIn()
    {
        using var s = await SeedAsync();
        s.Settings.Training.GuestsMayUpload = false;
        var visitor = new FakeTrainingVisitor();

        Assert.False((await s.Access(s.GuestGate(visitor)).MineAsync()).Visible);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg()));
        await s.Projects().CreateAsync(DrawnPhoto.Jpeg(2));
    }

    [Fact]
    public async Task ALevelChangedWhileThePhotoIsRead_StoresNothing()
    {
        using var s = await SeedAsync();
        var visitor = new FakeTrainingVisitor();
        using var turn = await s.Slots.EnterIntakeAsync(default);
        using var other = await s.Slots.EnterIntakeAsync(default);
        var upload = s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg());
        Assert.False(upload.IsCompleted);
        await using (var db = h.CreateContext())
        {
            db.TrainingInstanceSettings.Add(new TrainingInstanceSetting { Id = 1, Access = TrainingAccessLevel.SignedIn });
            await db.SaveChangesAsync();
        }

        turn.Dispose();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => upload);
        Assert.Equal((0, null), (s.StoredFiles(), visitor.Secret));
    }

    private static async Task<Guid> ReadyAsync(TrainingScenario s, FakeTrainingVisitor visitor)
    {
        // Prepared by an account, then handed to the guest: what matters here is the confirm.
        var id = await s.ReadyAsync();
        var guest = await s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg(9));
        await using var db = s.Harness.CreateContext();
        var owner = await db.TrainingProjects.Where(p => p.Id == guest).Select(p => p.OwnerGuestId).SingleAsync();
        await db.TrainingProjects.Where(p => p.Id == guest).ExecuteDeleteAsync();
        await db.TrainingProjects.Where(p => p.Id == id)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.OwnerUserId, (Guid?)null).SetProperty(p => p.OwnerGuestId, owner));
        return id;
    }

    private async Task<int> StampAsync(Guid id)
    {
        await using var db = h.CreateContext();
        return await db.TrainingProjects.Where(p => p.Id == id).Select(p => p.EditStamp).SingleAsync();
    }

    private async Task<long> StoredBytesAsync(Guid id)
    {
        await using var db = h.CreateContext();
        return await db.TrainingProjects.Where(p => p.Id == id).Select(p => p.StoredBytes).SingleAsync();
    }

    private async Task<TrainingScenario> SeedAsync()
    {
        var s = await TrainingScenario.SeedAsync(h);
        s.Settings.Training.OpenToEverybody = true;
        return s;
    }
}
