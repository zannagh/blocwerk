// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.EarlierPhotos;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Walls;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Who may switch a wall's training photos on and off, what is stored, and what ends it.</summary>
public sealed class TrainingWallConsentTests : IDisposable
{
    private const int Text = TrainingWallStatement.Version;

    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task OffByDefault_AndSwitchingOnRecordsWhoWhenAndWhichText_AndMakesNoPhoto()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.SeedPanelsAsync();
        Assert.Equal(new TrainingWallConsentState(false, null, false, true, 0), await s.Consents().GetAsync(h.WallId));

        await s.Consents().SwitchOnAsync(h.WallId, Text);

        await using var db = h.CreateContext();
        var row = await db.WallTrainingConsents.SingleAsync();
        Assert.Equal((h.WallId, h.Owner.Id, Text), (row.WallId, row.GivenByUserId, row.TextVersion));
        Assert.True(DateTimeOffset.UtcNow - row.GivenAt < TimeSpan.FromMinutes(1));
        Assert.True((await s.Consents().GetAsync(h.WallId))!.On);
        Assert.Empty(await db.TrainingProjects.ToListAsync());
    }

    [Fact]
    public async Task AnAdminOfTheWall_MayNeitherSeeNorChangeIt()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.SeedPanelsAsync();
        await MakeWallAdminAsync(s.Trainer.Id);
        await s.Consents().SwitchOnAsync(h.WallId, Text);
        s.ActAs(s.Trainer);

        Assert.Null(await s.Consents().GetAsync(h.WallId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Consents().SwitchOnAsync(h.WallId, Text));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Consents().SwitchOffAsync(h.WallId));
        await using var db = h.CreateContext();
        Assert.Equal(1, await db.WallTrainingConsents.CountAsync());
    }

    [Fact]
    public async Task ATabletAndAnApiKeySession_AreRefused_EvenForTheOwner()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.SeedPanelsAsync();
        foreach (var gate in new[] { s.Gate(TrainingScenario.Kiosk(h.WallId)), s.Gate(apiKey: TrainingScenario.ApiKey()) })
        {
            Assert.Null(await s.Consents(gate).GetAsync(h.WallId));
            await Assert.ThrowsAnyAsync<Exception>(() => s.Consents(gate).SwitchOnAsync(h.WallId, Text));
            await Assert.ThrowsAnyAsync<Exception>(() => s.Consents(gate).SwitchOffAsync(h.WallId));
        }

        await using var db = h.CreateContext();
        Assert.Empty(await db.WallTrainingConsents.ToListAsync());
    }

    [Fact]
    public async Task AnOwnerWithoutWallTraining_AndAnOldText_AreRefused()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        s.ActAs(h.Owner);
        Assert.Null(await s.Consents().GetAsync(h.WallId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Consents().SwitchOnAsync(h.WallId, Text));

        await s.SeedPanelsAsync();
        await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Consents().SwitchOnAsync(h.WallId, Text - 1));
    }

    [Fact]
    public async Task SwitchingOff_TakesBackEveryPhotoOfTheWall_AndNothingElse()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var confirmed = await s.MadeAsync();
        await s.DetectAsync(confirmed);
        await s.ConfirmAsync(confirmed);
        var uploaded = await s.Projects().CreateAsync(DrawnPhoto.Jpeg(5));
        Assert.Equal(2, (await s.Consents().GetAsync(h.WallId))!.Photos);

        // An administrator switched the owner's access off meanwhile: taking back stays possible.
        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(h.Owner.Id, false);
        s.ActAs(h.Owner);
        Assert.Equal(2, await s.Consents().SwitchOffAsync(h.WallId));

        await using var db = h.CreateContext();
        Assert.Empty(await db.WallTrainingConsents.ToListAsync());
        var left = await db.TrainingProjects.ToDictionaryAsync(p => p.Id);
        Assert.Equal(2, left.Count);
        Assert.Equal((TrainingProjectState.Withdrawn, null, null), (left[confirmed].State, left[confirmed].SourceWallId, left[confirmed].SourcePanelId));
        Assert.Equal(TrainingProjectState.Draft, left[uploaded].State);
        Assert.NotNull((await db.TrainingBundles.SingleAsync()).WithdrawnAt);
        Assert.Equal(2, s.StoredFiles());
        Assert.Equal(0, await s.Consents().SwitchOffAsync(h.WallId));
    }

    [Fact]
    public async Task ANewOwner_StartsWithTheSwitchOff_AndNothingMadeBefore()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.MadeAsync();
        await MakeWallAdminAsync(s.Trainer.Id);
        var deletion = new AccountDeletionService(
            h.DbContextFactory, h.BetaStorage, h.CurrentUser, NullLogger<AccountDeletionService>.Instance, trainingFiles: s.Store);

        Assert.True(await deletion.DeleteAsync(h.Owner.Id));

        await using var db = h.CreateContext();
        Assert.Equal(s.Trainer.Id, (await db.Walls.IgnoreQueryFilters().SingleAsync()).OwnerId);
        Assert.Empty(await db.WallTrainingConsents.ToListAsync());
        Assert.Empty(await db.TrainingProjects.ToListAsync());
        Assert.Equal(0, s.StoredFiles());
        s.ActAs(s.Trainer);
        Assert.False((await s.Consents().GetAsync(h.WallId))!.On);
    }

    [Fact]
    public async Task AnAgreementOfAnEarlierOwner_CountsForNothing()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var made = await s.MadeAsync();
        await s.DetectAsync(made);
        await s.ReadyToConfirmAsync(made);

        // Whatever gives a wall to somebody else one day: the row alone must not be enough.
        await using (var db = h.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().ExecuteUpdateAsync(u => u.SetProperty(w => w.OwnerId, s.Trainer.Id));
        }

        var stamp = await s.StampAsync(made);
        await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Bundles().ConfirmAsync(made, stamp));
        s.ActAs(s.Trainer);
        Assert.False((await s.Consents().GetAsync(h.WallId))!.On);
        Assert.Null(await s.WallPhotos().OfferAsync(h.WallId));

        await s.Consents().SwitchOnAsync(h.WallId, Text);

        await using var check = h.CreateContext();
        Assert.Equal(s.Trainer.Id, (await check.WallTrainingConsents.SingleAsync()).GivenByUserId);
        Assert.Empty(await check.TrainingProjects.ToListAsync());
        Assert.Equal(0, s.StoredFiles());
    }

    [Fact]
    public async Task DeletingTheWall_TakesItsPhotosBack()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var confirmed = await s.MadeAsync();
        await s.DetectAsync(confirmed);
        await s.ConfirmAsync(confirmed);
        var walls = new WallService(
            h.DbContextFactory, h.CurrentUser, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance, clipStorage: h.BetaStorage, trainingFiles: s.Store);

        await walls.DeleteWallAsync(h.WallId);

        await using var db = h.CreateContext();
        Assert.Empty(await db.Walls.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await db.WallTrainingConsents.IgnoreQueryFilters().ToListAsync());
        var left = await db.TrainingProjects.SingleAsync();
        Assert.Equal((confirmed, TrainingProjectState.Withdrawn), (left.Id, left.State));
        Assert.NotNull((await db.TrainingBundles.SingleAsync()).WithdrawnAt);
        Assert.Equal(0, s.StoredFiles());
    }

    [Fact]
    public async Task MergingTheOwnersAccounts_KeepsTheAgreement()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var made = await s.MadeAsync();

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(h.Owner.Id, s.Trainer.Id);

        s.ActAs(s.Trainer);
        var state = await s.Consents().GetAsync(h.WallId);
        Assert.Equal((true, 2), (state!.On, state.Photos));
        Assert.NotNull(await s.Projects().GetAsync(made));
    }

    [Fact]
    public async Task RemovingAnEarlierWallPhoto_TakesBackItsTrainingPhoto_AndLeavesTheSwitchOn()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.MadeAsync();
        await using (var db = h.CreateContext())
        {
            var newer = new WallPanel { WallId = h.WallId, Generation = 4, Photo = DrawnPhoto.Jpeg(13), PhotoContentType = "image/jpeg" };
            db.WallPanels.Add(newer);
            await db.SaveChangesAsync();
            await db.Walls.Where(w => w.Id == h.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.CurrentGeneration, 4));
        }

        var removal = new EarlierPhotoService(
            h.DbContextFactory,
            h.CurrentUser,
            Substitute.For<ICaptureFileStore>(),
            new RemovedPhotoFiles(h.RootContextFactory, Substitute.For<IImageVariantEraser>()),
            new GalleryCopies(Substitute.For<IWallImageStorage>()),
            NullLogger<EarlierPhotoService>.Instance,
            trainingFiles: s.Store);
        await removal.RemoveAsync(h.WallId, EarlierPhotoKind.Panel, s.LeftPanel);

        await using var check = h.CreateContext();
        Assert.Equal(s.RightPanel, (await check.TrainingProjects.SingleAsync()).SourcePanelId);
        Assert.Equal(2, s.StoredFiles());
        Assert.True((await s.Consents().GetAsync(h.WallId))!.On);
    }

    private async Task MakeWallAdminAsync(Guid userId)
    {
        await using var db = h.CreateContext();
        await db.WallMembers.Where(m => m.UserId == userId).ExecuteUpdateAsync(u => u.SetProperty(m => m.Role, WallRole.Admin));
    }
}
