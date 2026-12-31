// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.WallTraining;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>What stays of a forgotten visitor's photo, and an upload that meets the sign-in's takeover.</summary>
public sealed class TrainingGuestLeftoverTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task OnlyApprovedVersionsStay_AndAnApprovalTakenBack_RemovesTheRest()
    {
        using var s = await SeedAsync(h);
        var visitor = new FakeTrainingVisitor();
        var id = await s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg());
        await using (var db = h.CreateContext())
        {
            db.TrainingBundles.Add(Version(id, 1, DateTimeOffset.UtcNow, "approved.zip"));
            db.TrainingBundles.Add(Version(id, 2, null, "waiting.zip"));
            await db.SaveChangesAsync();
        }

        await s.LastSeenAsync(TimeSpan.FromDays(31));
        await s.Guests().ExpireAsync();

        await using (var db = h.CreateContext())
        {
            Assert.Equal(1, (await db.TrainingBundles.SingleAsync()).Version);
            var left = await db.TrainingProjects.SingleAsync();
            Assert.Equal((string.Empty, 10L), (left.ImageFile, left.StoredBytes));
            await db.TrainingBundles.ExecuteUpdateAsync(u => u.SetProperty(b => b.ApprovedAt, (DateTimeOffset?)null));
        }

        await s.Guests().ExpireAsync();

        await using var after = h.CreateContext();
        Assert.Empty(await after.TrainingProjects.ToListAsync());
        Assert.Empty(await after.TrainingBundles.ToListAsync());
    }

    [Fact]
    public async Task SigningInWhileAPhotoIsRead_LeavesNoPhotoWithoutAnOwner()
    {
        using var s = await SeedAsync(h);
        var visitor = new FakeTrainingVisitor();
        await s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg());
        using var first = await s.Slots.EnterIntakeAsync(default);
        using var second = await s.Slots.EnterIntakeAsync(default);
        var upload = s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg(2));
        Assert.False(upload.IsCompleted);

        await s.Guests().TakeOverAsync(visitor.Secret!, s.Trainer.Id);
        first.Dispose();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => upload);
        await using var db = h.CreateContext();
        Assert.Equal(s.Trainer.Id, (await db.TrainingProjects.SingleAsync()).OwnerUserId);
    }

    [PostgresFact]
    public async Task OnPostgres_ATakeOverDuringTheUploadsSave_WaitsAndMovesThatPhotoToo()
    {
        using var pg = new WallTestHarness(PostgresTestDatabase.Create());
        using var s = await SeedAsync(pg);
        var visitor = new FakeTrainingVisitor();
        await s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg());
        Task<int>? taking = null;
        var paused = new BeforeSave(async () =>
        {
            taking = Task.Run(() => s.Guests().TakeOverAsync(visitor.Secret!, s.Trainer.Id));
            await Task.Delay(TimeSpan.FromSeconds(1));
            Assert.False(taking.IsCompleted);
        });
        var uploading = new TrainingProjectService(
            new InterceptedFactory(pg.DbContextFactory.ConnectionString, paused), s.GuestGate(visitor), new TrainingQuota(s.Settings),
            new TrainingImageIntake(s.Settings), s.Store, s.Slots, NullLogger<TrainingProjectService>.Instance, settings: s.Settings, visitor: visitor);

        await uploading.CreateAsync(DrawnPhoto.Jpeg(2));

        Assert.Equal(2, await taking!);
        await using var db = pg.CreateContext();
        Assert.Equal(2, await db.TrainingProjects.CountAsync(p => p.OwnerUserId == s.Trainer.Id));
    }

    private static TrainingBundle Version(Guid projectId, int number, DateTimeOffset? approved, string file) => new()
    {
        ProjectId = projectId, Version = number, ConfirmedAt = DateTimeOffset.UtcNow, ApprovedAt = approved, File = file, SizeBytes = 10,
    };

    private static async Task<TrainingScenario> SeedAsync(WallTestHarness harness)
    {
        var s = await TrainingScenario.SeedAsync(harness);
        s.Settings.Training.OpenToEverybody = true;
        return s;
    }
}
