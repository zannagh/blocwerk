// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Blocwerk.Web.WallTraining;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Moving needs room in the account; sending and uploading are limited.</summary>
public sealed class TrainingGuestRoomTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMoveThatDoesNotFit_MovesNothing(bool byCount)
    {
        using var s = await SeedAsync(h);
        await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var visitor = new FakeTrainingVisitor();
        await s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg(2));
        await s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg(3));
        if (byCount)
        {
            s.Settings.Training.MaxProjectsPerUser = 2;
        }
        else
        {
            s.Settings.Training.QuotaBytes = (await s.Projects().UsageAsync()).Bytes + 1;
        }

        await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Guests().TakeOverAsync(visitor.Secret!, s.Trainer.Id));

        Assert.Single(await s.Projects().ListAsync());
        Assert.Equal(2, (await s.GuestProjects(visitor).ListAsync()).Count);
    }

    [PostgresFact]
    public async Task OnPostgres_TwoMovesAtOnce_DoNotPassTheAccountsLimit()
    {
        using var pg = new WallTestHarness(PostgresTestDatabase.Create());
        using var s = await SeedAsync(pg);
        s.Settings.Training.MaxProjectsPerUser = 1;
        var first = new FakeTrainingVisitor();
        var second = new FakeTrainingVisitor();
        await s.GuestProjects(first).CreateAsync(DrawnPhoto.Jpeg());
        await s.GuestProjects(second).CreateAsync(DrawnPhoto.Jpeg(2));

        var moves = new[] { first, second }
            .Select(v => Task.Run(() => s.Guests().TakeOverAsync(v.Secret!, s.Trainer.Id)))
            .ToList();
        await Assert.ThrowsAsync<TrainingRefusedException>(() => Task.WhenAll(moves));

        await using var db = pg.CreateContext();
        Assert.Equal(1, await db.TrainingProjects.CountAsync(p => p.OwnerUserId == s.Trainer.Id));
        Assert.Equal(1, await db.TrainingProjects.CountAsync(p => p.OwnerGuestId != null));
    }

    [Fact]
    public async Task APhoto_HasAtMostTwentyVersions()
    {
        using var s = await SeedAsync(h);
        var id = await s.ReadyAsync();
        await using (var db = h.CreateContext())
        {
            db.TrainingBundles.Add(new TrainingBundle { ProjectId = id, Version = TrainingBundleService.MaxVersions });
            await db.SaveChangesAsync();
        }

        var refused = await Assert.ThrowsAsync<TrainingRefusedException>(
            async () => await s.Bundles().ConfirmAsync(id, await s.StampAsync(id)));

        Assert.Contains("20 times", refused.Message);
    }

    [Fact]
    public async Task AVisitor_TriesTenConfirmsAnHour()
    {
        using var s = await SeedAsync(h);
        var visitor = new FakeTrainingVisitor();
        var id = await s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg());
        var bundles = s.Bundles(s.GuestGate(visitor));
        for (var i = 0; i < TrainingConfirmLimit.PerHour; i++)
        {
            var other = await Assert.ThrowsAsync<TrainingRefusedException>(() => bundles.ConfirmAsync(id, 0));
            Assert.NotEqual(TrainingConfirmLimit.Refusal, other.Message);
        }

        var refused = await Assert.ThrowsAsync<TrainingRefusedException>(() => bundles.ConfirmAsync(id, 0));

        Assert.Equal(TrainingConfirmLimit.Refusal, refused.Message);
    }

    [Fact]
    public async Task ThePermissionNote_GoesFromTheVersionThatStays()
    {
        using var s = await SeedAsync(h);
        var visitor = new FakeTrainingVisitor();
        var id = await s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg());
        await using (var db = h.CreateContext())
        {
            db.TrainingBundles.Add(new TrainingBundle
            {
                ProjectId = id, Version = 1, ApprovedAt = DateTimeOffset.UtcNow, File = "v.zip", RightsDetail = "Kim said yes",
            });
            await db.SaveChangesAsync();
        }

        await s.LastSeenAsync(TimeSpan.FromDays(31));
        await s.Guests().ExpireAsync();

        await using var after = h.CreateContext();
        Assert.Null((await after.TrainingBundles.SingleAsync()).RightsDetail);
    }

    [Fact]
    public void OnlyFourVisitorsUpload_AtTheSameMoment()
    {
        using var limit = new GuestUploadLimit();
        var held = Enumerable.Range(1, GuestUploadLimit.AtOnceAll)
            .Select(i => limit.TryEnter(System.Net.IPAddress.Parse($"10.0.0.{i}")))
            .ToList();
        Assert.All(held, Assert.NotNull);

        Assert.Null(limit.TryEnter(System.Net.IPAddress.Parse("10.0.1.1")));
        held[0]!.Dispose();
        using var next = limit.TryEnter(System.Net.IPAddress.Parse("10.0.1.1"));

        Assert.NotNull(next);
        held.ForEach(p => p!.Dispose());
    }

    private static async Task<TrainingScenario> SeedAsync(WallTestHarness harness)
    {
        var s = await TrainingScenario.SeedAsync(harness);
        s.Settings.Training.OpenToEverybody = true;
        return s;
    }
}
