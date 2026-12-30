// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Each sending stores one more file: it counts against the person's bytes like a new photo.</summary>
public sealed class TrainingSendQuotaTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task SendingAgainAndAgain_StopsAtThePersonsBytes_AndKeepsTheLabels()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        Assert.True(await s.Bundles().EditAgainAsync(id));
        var (files, usage, stamp) = (s.StoredFiles(), await s.Projects().UsageAsync(), await s.StampAsync(id));
        s.Settings.Training.QuotaBytes = usage.Bytes + 100;

        var refused = await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Bundles().ConfirmAsync(id, stamp));

        Assert.Contains("Your labels are saved", refused.Message);
        Assert.Contains("Delete a photo", refused.Message);
        Assert.Equal((files, usage.Bytes), (s.StoredFiles(), (await s.Projects().UsageAsync()).Bytes));
        await using var db = h.CreateContext();
        Assert.Equal(1, await db.TrainingBundles.CountAsync());
        Assert.Equal(TrainingProjectState.Draft, (await db.TrainingProjects.SingleAsync()).State);
    }

    [Fact]
    public async Task TheCheckBeforeSending_SaysThatItDoesNotFit_AndNothingWhenItDoes()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();

        var fits = await s.Bundles().CheckAsync(id);
        s.Settings.Training.QuotaBytes = (await s.Projects().UsageAsync()).Bytes + 100;
        var full = await s.Bundles().CheckAsync(id);
        var refused = await Assert.ThrowsAsync<TrainingRefusedException>(async () => await s.Bundles().ConfirmAsync(id, await s.StampAsync(id)));

        Assert.True(fits!.CanConfirm);
        Assert.Null(fits.NoRoom);
        Assert.False(full!.CanConfirm);
        Assert.Equal(refused.Message, full.NoRoom);
        Assert.Contains(refused.Message, full.Blocks);
    }

    /// <summary>What the refusal tells them to do has to work.</summary>
    [Fact]
    public async Task AfterDeletingAnotherPhoto_TheSamePhotoIsSent()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var other = await s.Projects().CreateAsync(DrawnPhoto.Jpeg(2));
        var id = await s.ReadyAsync();
        s.Settings.Training.QuotaBytes = (await s.Projects().UsageAsync()).Bytes + 100;
        await Assert.ThrowsAsync<TrainingRefusedException>(async () => await s.Bundles().ConfirmAsync(id, await s.StampAsync(id)));

        Assert.True(await s.Projects().DeleteAsync(other));

        Assert.Equal(1, await s.Bundles().ConfirmAsync(id, await s.StampAsync(id)));
    }

    [Fact]
    public async Task SomebodyWithAsManyPhotosAsAllowed_CanStillSendThem()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        s.Settings.Training.MaxProjectsPerUser = 1;

        Assert.Equal(1, await s.Bundles().ConfirmAsync(id, await s.StampAsync(id)));
    }
}
