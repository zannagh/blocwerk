// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.PanelCrop;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Blocwerk.Core.WallTraining.Walls;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>The wall's switch goes off while something of the wall is still being made, detected or confirmed.</summary>
public sealed class TrainingWallRaceTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task SwitchedOffBeforeThePhotoIsStored_NothingIsMade()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.SeedPanelsAsync();
        await s.Consents().SwitchOnAsync(h.WallId, TrainingWallStatement.Version);
        var off = new BeforeTransaction(() => s.Consents().SwitchOffAsync(h.WallId));

        var result = await s.WallPhotos(new InterceptedFactory(h.DbContextFactory.ConnectionString, off)).MakeAsync(h.WallId, TrainingScenario.Generation);

        Assert.True(off.Ran);
        Assert.Empty(result.Made);
        Assert.All(result.Refused, r => Assert.Equal(TrainingWallPhotoService.SwitchedOff, r.Message));
        await AssertNothingLeftAsync(h, s);
    }

    [Fact]
    public Task SwitchedOffWhileTheDetectorRuns_ItsAnswerIsWrittenNowhere() => DetectorLosesAsync(new WallTestHarness());

    [PostgresFact]
    public Task OnPostgres_SwitchedOffWhileTheDetectorRuns_ItsAnswerIsWrittenNowhere() =>
        DetectorLosesAsync(new WallTestHarness(PostgresTestDatabase.Create()));

    [Fact]
    public Task SwitchedOffRightBeforeAConfirm_TheConfirmIsRefused() => ConfirmLosesAsync(new WallTestHarness(), duringSave: false);

    [PostgresFact]
    public Task OnPostgres_SwitchedOffDuringAConfirm_TheConfirmFails() =>
        ConfirmLosesAsync(new WallTestHarness(PostgresTestDatabase.Create()), duringSave: true);

    [PostgresFact]
    public async Task OnPostgres_SwitchingOffWhileAPhotoIsBeingStored_WaitsForIt_AndTakesItBack()
    {
        using var pg = new WallTestHarness(PostgresTestDatabase.Create());
        using var s = await TrainingScenario.SeedAsync(pg);
        await s.SeedPanelsAsync();
        await s.Consents().SwitchOnAsync(pg.WallId, TrainingWallStatement.Version);
        Task<int>? off = null;
        var waited = false;
        var storing = new BeforeSave(async () =>
        {
            off = Task.Run(() => s.Consents().SwitchOffAsync(pg.WallId));
            waited = await Task.WhenAny(off, Task.Delay(TimeSpan.FromSeconds(1))) != off;
        });

        await s.WallPhotos(new InterceptedFactory(pg.DbContextFactory.ConnectionString, storing)).MakeAsync(pg.WallId, TrainingScenario.Generation);
        var takenBack = await off!;

        Assert.True(waited);
        Assert.True(takenBack >= 1);
        await AssertNothingLeftAsync(pg, s);
    }

    [PostgresFact]
    public async Task OnPostgres_MergingTheOwnerWhileAPhotoIsBeingStored_MovesThePhotoToo()
    {
        using var pg = new WallTestHarness(PostgresTestDatabase.Create());
        using var s = await TrainingScenario.SeedAsync(pg);
        await s.SeedPanelsAsync();
        await s.Consents().SwitchOnAsync(pg.WallId, TrainingWallStatement.Version);
        var merges = new AccountMergeService(pg.DbContextFactory, NullLogger<AccountMergeService>.Instance);
        Task? merge = null;
        var waited = false;
        var storing = new BeforeSave(async () =>
        {
            merge = Task.Run(() => merges.MergeUsersAsync(pg.Owner.Id, s.Trainer.Id));
            waited = await Task.WhenAny(merge, Task.Delay(TimeSpan.FromSeconds(2))) != merge;
        });

        // The second photo finds the wall with its new owner; what becomes of it is not the point here.
        await Record.ExceptionAsync(
            () => s.WallPhotos(new InterceptedFactory(pg.DbContextFactory.ConnectionString, storing)).MakeAsync(pg.WallId, TrainingScenario.Generation));
        await merge!;

        Assert.True(waited);
        await using var db = pg.CreateContext();
        var kept = await db.TrainingProjects.SingleAsync(p => p.SourcePanelId == s.LeftPanel);
        Assert.Equal(s.Trainer.Id, kept.OwnerUserId);
    }

    [PostgresFact]
    public async Task OnPostgres_CroppingWhileThePhotoIsBeingStored_WaitsForIt_AndTakesItBack()
    {
        using var pg = new WallTestHarness(PostgresTestDatabase.Create());
        using var s = await TrainingScenario.SeedAsync(pg);
        await s.SeedPanelsAsync();
        await s.Consents().SwitchOnAsync(pg.WallId, TrainingWallStatement.Version);
        var crops = new PanelCropService(pg.DbContextFactory, pg.CurrentUser, NullLogger<PanelCropService>.Instance, trainingFiles: s.Store);
        Task? crop = null;
        var waited = false;
        var storing = new BeforeSave(async () =>
        {
            crop = Task.Run(() => crops.CropAsync(pg.WallId, s.LeftPanel, new PanelCropRect(0, 0, 0.9, 1), confirmRemovals: true));
            waited = await Task.WhenAny(crop, Task.Delay(TimeSpan.FromSeconds(1))) != crop;
        });

        await s.WallPhotos(new InterceptedFactory(pg.DbContextFactory.ConnectionString, storing)).MakeAsync(pg.WallId, TrainingScenario.Generation);
        await crop!;

        Assert.True(waited);
        await using var db = pg.CreateContext();
        Assert.Equal(s.RightPanel, (await db.TrainingProjects.SingleAsync()).SourcePanelId);
        Assert.Equal(2, s.StoredFiles());
    }

    [PostgresFact]
    public async Task OnPostgres_AConfirmThatCommitsJustBeforeTheSwitchGoesOff_IsWithdrawn()
    {
        using var pg = new WallTestHarness(PostgresTestDatabase.Create());
        using var s = await TrainingScenario.SeedAsync(pg);
        var made = await s.MadeAsync();
        await s.DetectAsync(made);
        await s.ReadyToConfirmAsync(made);
        var stamp = await s.StampAsync(made);
        var confirm = new BeforeTransaction(() => s.Bundles().ConfirmAsync(made, stamp));

        await s.Consents(factory: new InterceptedFactory(pg.DbContextFactory.ConnectionString, confirm)).SwitchOffAsync(pg.WallId);

        Assert.True(confirm.Ran);
        await using var db = pg.CreateContext();
        Assert.NotNull((await db.TrainingBundles.SingleAsync()).WithdrawnAt);
        Assert.Equal(TrainingProjectState.Withdrawn, (await db.TrainingProjects.SingleAsync()).State);
        Assert.Equal(0, s.StoredFiles());
    }

    private static async Task DetectorLosesAsync(WallTestHarness harness)
    {
        using var _ = harness;
        using var s = await TrainingScenario.SeedAsync(harness);
        var made = await s.MadeAsync();
        var asked = 0;
        var detector = Substitute.For<IHoldDetectionService>();
        detector.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>()).Returns(async _ =>
        {
            asked++;
            await s.Consents().SwitchOffAsync(harness.WallId);
            return [new DetectedHold(0.3, 0.4, 0.05, null, 0.9)];
        });

        await s.Runner(detector).RunAsync(made, CancellationToken.None);

        Assert.Equal(1, asked);
        await AssertNothingLeftAsync(harness, s);
    }

    private static async Task ConfirmLosesAsync(WallTestHarness harness, bool duringSave)
    {
        using var _ = harness;
        using var s = await TrainingScenario.SeedAsync(harness);
        var made = await s.MadeAsync();
        await s.DetectAsync(made);
        await s.ReadyToConfirmAsync(made);
        var stamp = await s.StampAsync(made);
        Task Off() => s.Consents().SwitchOffAsync(harness.WallId);
        var factory = duringSave
            ? new InterceptedFactory(harness.DbContextFactory.ConnectionString, new BeforeSave(Off))
            : new InterceptedFactory(harness.DbContextFactory.ConnectionString, new BeforeTransaction(Off));
        var confirming = new TrainingBundleService(factory, s.Gate(), new TrainingQuota(s.Settings), s.Store, s.Slots, s.Confirms, NullLogger<TrainingBundleService>.Instance);

        await Assert.ThrowsAnyAsync<Exception>(() => confirming.ConfirmAsync(made, stamp));

        await AssertNothingLeftAsync(harness, s);
    }

    private static async Task AssertNothingLeftAsync(WallTestHarness harness, TrainingScenario s)
    {
        await using var db = harness.CreateContext();
        Assert.Empty(await db.WallTrainingConsents.ToListAsync());
        Assert.Empty(await db.TrainingProjects.ToListAsync());
        Assert.Empty(await db.TrainingBundles.ToListAsync());
        Assert.Equal(0, s.StoredFiles());
    }
}
