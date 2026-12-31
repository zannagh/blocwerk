// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>A visitor without an account: what creates them, what they may do, and that they see only their own.</summary>
public sealed class TrainingGuestTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task LookingMakesNoGuest_AndTheFirstUploadStoresOnlyTheSecretsHash()
    {
        using var s = await SeedAsync();
        var visitor = new FakeTrainingVisitor();
        var projects = s.GuestProjects(visitor);

        Assert.Equal(new TrainingEntry(true, false, NoticeUnread: true, Guest: true), await s.Access(s.GuestGate(visitor)).MineAsync());
        Assert.Empty(await projects.ListAsync());
        await s.Access(s.GuestGate(visitor)).ReadNoticeAsync(TrainingNotice.Version);
        await projects.EnsureCanUploadAsync(0);
        Assert.Equal(0, await GuestCountAsync());

        var id = await projects.CreateAsync(DrawnPhoto.Jpeg());

        await using var db = h.CreateContext();
        var guest = await db.TrainingGuests.SingleAsync();
        Assert.Equal(TrainingGuests.Hash(visitor.Secret!), guest.SecretHash);
        Assert.NotEqual(visitor.Secret, guest.SecretHash);
        var project = await db.TrainingProjects.SingleAsync(p => p.Id == id);
        Assert.Equal((null, guest.Id), (project.OwnerUserId, project.OwnerGuestId));
        Assert.Equal(id, Assert.Single(await projects.ListAsync()).Id);
    }

    [Fact]
    public async Task WithoutTheAcceptedNotice_NothingIsStored()
    {
        using var s = await SeedAsync();
        var visitor = new FakeTrainingVisitor { AcceptedNotice = TrainingNotice.Version - 1 };

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg()));

        Assert.Equal((0, 0, null), (await GuestCountAsync(), s.StoredFiles(), visitor.Secret));
    }

    [Fact]
    public async Task NobodySeesAnothersPhotos()
    {
        using var s = await SeedAsync();
        var theirs = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var first = new FakeTrainingVisitor();
        var second = new FakeTrainingVisitor();
        var guests = await s.GuestProjects(first).CreateAsync(DrawnPhoto.Jpeg(2));
        await s.GuestProjects(second).CreateAsync(DrawnPhoto.Jpeg(3));

        await CannotReachAsync(s, s.GuestGate(second), s.GuestProjects(second), guests);
        await CannotReachAsync(s, s.GuestGate(first), s.GuestProjects(first), theirs);
        await CannotReachAsync(s, s.GuestGate(new FakeTrainingVisitor()), s.GuestProjects(new FakeTrainingVisitor()), guests);
        foreach (var user in new[] { s.Trainer, s.Admin })
        {
            s.ActAs(user);
            await CannotReachAsync(s, s.Gate(), s.Projects(), guests);
        }

        Assert.NotNull(await s.GuestProjects(first).PreviewPathAsync(guests));
    }

    [Theory]
    [InlineData(TrainingAccessLevel.SignedIn)]
    [InlineData(TrainingAccessLevel.Named)]
    public async Task WhenNotOpenToEverybody_AGuestAddsNothing_ButStillSeesAndDeletes(TrainingAccessLevel level)
    {
        using var s = await SeedAsync();
        var visitor = new FakeTrainingVisitor();
        var id = await s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg());
        s.ActAs(s.Admin);
        await s.Access().SetLevelAsync(level);

        var refused = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg(2)));
        Assert.Equal(TrainingGate.SignInMessage, refused.Message);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.GuestProjects(new FakeTrainingVisitor()).CreateAsync(DrawnPhoto.Jpeg(3)));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.GuestProjects(visitor).RenameAsync(id, "x"));
        Assert.NotNull(await s.GuestProjects(visitor).GetAsync(id));
        Assert.True(await s.GuestProjects(visitor).DeleteAsync(id));
        Assert.Equal(0, s.StoredFiles());
    }

    [Fact]
    public async Task ATablet_IsNoGuest()
    {
        using var s = await SeedAsync();
        var visitor = new FakeTrainingVisitor();
        var gate = s.GuestGate(visitor, TrainingScenario.Kiosk(h.WallId));

        Assert.False((await s.Access(gate).MineAsync()).Visible);
    }

    [Fact]
    public async Task AGuestHoldsFivePhotos()
    {
        using var s = await SeedAsync();
        var visitor = new FakeTrainingVisitor();
        for (var seed = 1; seed <= 5; seed++)
        {
            await s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg(seed));
        }

        await Assert.ThrowsAsync<TrainingRefusedException>(() => s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg(6)));

        Assert.Equal(5, (await s.GuestProjects(visitor).UsageAsync()).Projects);
    }

    [Fact]
    public async Task AFullLine_RefusesGuests_ButNoSignedInPerson()
    {
        using var s = await SeedAsync();
        await s.GuestProjects(new FakeTrainingVisitor()).CreateAsync(DrawnPhoto.Jpeg());
        await using (var db = h.CreateContext())
        {
            var one = await db.TrainingProjects.AsNoTracking().SingleAsync();
            for (var i = 1; i < 20; i++)
            {
                one.Id = Guid.NewGuid();
                db.Add(one);
                await db.SaveChangesAsync();
                db.ChangeTracker.Clear();
            }
        }

        var refused = await Assert.ThrowsAsync<TrainingRefusedException>(
            () => s.GuestProjects(new FakeTrainingVisitor()).CreateAsync(DrawnPhoto.Jpeg(2)));

        Assert.Equal(TrainingProjectService.QueueFull, refused.Message);
        await s.Projects().CreateAsync(DrawnPhoto.Jpeg(3));
    }

    private static async Task CannotReachAsync(TrainingScenario s, TrainingGate gate, TrainingProjectService projects, Guid id)
    {
        Assert.Null(await projects.GetAsync(id));
        Assert.Null(await projects.PreviewPathAsync(id));
        Assert.False(await projects.IsMineAsync(id));
        Assert.DoesNotContain(await projects.ListAsync(), p => p.Id == id);
        Assert.False(await projects.DeleteAsync(id));
        Assert.Null(await s.Drafts(gate: gate).GetAsync(id));
        Assert.Empty(await s.Bundles(gate).VersionsAsync(id));
        Assert.False(await s.Bundles(gate).WithdrawAsync(id));
        await AssertRefusedAsync(async () => Assert.False(await s.Bundles(gate).EditAgainAsync(id)));
        await AssertRefusedAsync(async () => Assert.False(await s.Drafts(gate: gate).RetryDetectionAsync(id)));
        await AssertRefusedAsync(async () => Assert.Equal(
            TrainingSaveOutcome.NotFound, (await s.Drafts(gate: gate).SaveAreasAsync(id, 0, [], wholeImageChecked: true)).Outcome));
        await Assert.ThrowsAnyAsync<Exception>(() => s.Bundles(gate).ConfirmAsync(id, 0));
    }

    // Nothing of another's is changed: the answer is "no such photo", or a refusal for one who has uploaded nothing yet.
    private static async Task AssertRefusedAsync(Func<Task> act)
    {
        try
        {
            await act();
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private async Task<TrainingScenario> SeedAsync()
    {
        var s = await TrainingScenario.SeedAsync(h);
        s.Settings.Training.OpenToEverybody = true;
        return s;
    }

    private async Task<int> GuestCountAsync()
    {
        await using var db = h.CreateContext();
        return await db.TrainingGuests.CountAsync();
    }
}
