// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>How a guest ends: signing in takes their photos over, and 30 days without a visit delete them.</summary>
public sealed class TrainingGuestEndTests : IDisposable
{
    private static readonly TimeSpan Month = TimeSpan.FromDays(30);
    private readonly WallTestHarness h = new();
    private TrainingScenario? scenario;

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task SigningIn_MovesEveryPhoto_PastTheAccountsLimit()
    {
        using var s = await SeedAsync();
        s.Settings.Training.MaxProjectsPerUser = 1;
        await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var visitor = new FakeTrainingVisitor();
        await s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg(2));
        await s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg(3));
        var files = s.StoredFiles();

        Assert.Equal(2, await s.Guests().TakeOverAsync(visitor.Secret!, s.Trainer.Id));

        Assert.Equal(3, (await s.Projects().ListAsync()).Count);
        Assert.Equal(files, s.StoredFiles());
        await using var db = h.CreateContext();
        Assert.Empty(await db.TrainingGuests.ToListAsync());
        Assert.False(await db.TrainingProjects.AnyAsync(p => p.OwnerGuestId != null));
        Assert.Equal(0, await s.Guests().TakeOverAsync(visitor.Secret!, s.Stranger.Id));
    }

    [Fact]
    public async Task ThirtyDaysAfterTheLastVisit_EverythingGoesButWhatWasApproved()
    {
        using var s = await SeedAsync();
        var visitor = new FakeTrainingVisitor();
        var approved = await s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg());
        await s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg(2));
        await ApproveAsync(approved);
        await s.LastSeenAsync(Month - TimeSpan.FromHours(1));
        Assert.Equal(0, await s.Guests().ExpireAsync());

        await s.LastSeenAsync(Month + TimeSpan.FromHours(1));
        Assert.Equal(1, await s.Guests().ExpireAsync());

        await using var db = h.CreateContext();
        var left = await db.TrainingProjects.SingleAsync();
        Assert.Equal((approved, null, null), (left.Id, left.OwnerUserId, left.OwnerGuestId));
        Assert.Empty(await db.TrainingGuests.ToListAsync());

        // The approved version's file only: no original, no preview, nothing of the other.
        Assert.Equal(1, s.StoredFiles());
        Assert.Equal((string.Empty, string.Empty, null), (left.ImageFile, left.PreviewFile, left.DraftJson));
        Assert.Empty(await db.TrainingProjects.OwnedBy(TrainingOwner.NothingYet).ToListAsync());
    }

    [Fact]
    public async Task AVisit_StartsTheThirtyDaysAgain()
    {
        using var s = await SeedAsync();
        var visitor = new FakeTrainingVisitor();
        await s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg());
        await s.LastSeenAsync(Month - TimeSpan.FromDays(1));

        Assert.True(await s.Guests().VisitAsync(visitor.Secret!));

        await using var db = h.CreateContext();
        var seen = (await db.TrainingGuests.SingleAsync()).LastSeenAt;
        Assert.True(DateTimeOffset.UtcNow - seen < TimeSpan.FromMinutes(5));
        await s.LastSeenAsync(Month);
        Assert.False(await s.Guests().VisitAsync(visitor.Secret!));
        Assert.False(await s.Guests().VisitAsync(TrainingGuests.NewSecret()));
    }

    [Fact]
    public async Task SignedInPeople_GoBeforeGuestsInTheLine()
    {
        var line = new TrainingDetectionLine();
        var (guest, first, second) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        line.Add(guest, Guid.NewGuid(), guest: true);
        line.Add(first, Guid.NewGuid());
        line.Add(second, Guid.NewGuid());

        Guid[] order = [await line.TakeAsync(default), await line.TakeAsync(default), await line.TakeAsync(default)];

        Assert.Equal(new Guid[] { first, second, guest }, order);
    }

    private async Task ApproveAsync(Guid projectId)
    {
        var file = $"{Guid.NewGuid():N}.zip";
        await using var db = h.CreateContext();
        db.TrainingBundles.Add(new Entities.TrainingBundle
        {
            ProjectId = projectId, Version = 1, ConfirmedAt = DateTimeOffset.UtcNow, ApprovedAt = DateTimeOffset.UtcNow, File = file,
        });
        await db.SaveChangesAsync();
        var folder = Path.GetDirectoryName(scenario!.Store.Files.ResolvePhysicalPath((await db.TrainingProjects.SingleAsync(p => p.Id == projectId)).ImageFile))!;
        await File.WriteAllBytesAsync(Path.Combine(folder, file), [1]);
    }

    private async Task<TrainingScenario> SeedAsync()
    {
        scenario = await TrainingScenario.SeedAsync(h);
        scenario.Settings.Training.OpenToEverybody = true;
        return scenario;
    }
}
