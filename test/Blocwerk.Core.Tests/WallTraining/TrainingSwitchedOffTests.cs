// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Walls;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>One person left out: off is an answer of its own, and it wins over an instance open to everybody.</summary>
public sealed class TrainingSwitchedOffTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task SwitchedOff_StaysOff_WhenTheInstanceIsOpenToEverybody()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(s.Trainer.Id, false);
        await s.Access().SetEnabledAsync(s.Stranger.Id, false);
        s.Settings.Training.OpenToEverybody = true;

        s.ActAs(s.Trainer);
        Assert.Equal(new TrainingEntry(false, true), await s.Access().MineAsync());
        var refused = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Projects().CreateAsync(DrawnPhoto.Jpeg(2)));
        Assert.Equal(TrainingGate.NotEnabledMessage, refused.Message);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Access().ReadNoticeAsync(TrainingNotice.Version));
        Assert.True(await s.Projects().DeleteAsync(id));

        s.ActAs(s.Stranger);
        Assert.False((await s.Access().MineAsync()).Visible);
        s.ActAs(h.Owner);
        Assert.True((await s.Access().MineAsync()).Enabled);
    }

    [Fact]
    public async Task TheAnswer_CanBeChanged_AndNamesWhoGaveIt()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        s.ActAs(s.Admin);

        await s.Access().SetEnabledAsync(s.Trainer.Id, false);
        var off = await RowAsync(s.Trainer.Id);
        await s.Access().SetEnabledAsync(s.Trainer.Id, false);
        var again = await RowAsync(s.Trainer.Id);
        await s.Access().SetEnabledAsync(s.Trainer.Id, true);
        var on = await RowAsync(s.Trainer.Id);

        Assert.NotNull(off.SwitchedOffAt);
        Assert.Equal(s.Admin.Id, off.SwitchedOffByUserId);
        Assert.Equal(off.SwitchedOffAt, again.SwitchedOffAt);
        Assert.Null(on.SwitchedOffAt);
        Assert.Null(on.SwitchedOffByUserId);
        s.ActAs(s.Trainer);
        Assert.True((await s.Access().MineAsync()).Enabled);
    }

    [Fact]
    public async Task TheAdministratorsList_KeepsWhoIsOff_AndSaysWhatEachGets()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(s.Trainer.Id, false);

        var off = Assert.Single(await s.Access().ListUsersAsync(null));
        Assert.Equal((s.Trainer.Id, false, true), (off.UserId, off.Enabled, off.Decided));
        Assert.Equal((false, false), await StateOfStrangerAsync(s));

        s.Settings.Training.OpenToEverybody = true;
        Assert.Equal((true, false), await StateOfStrangerAsync(s));
        Assert.False(Assert.Single(await s.Access().ListUsersAsync(null)).Enabled);
    }

    /// <summary>Joining accounts is no way back in, whichever of the two was switched off.</summary>
    [Theory]
    [InlineData(false, null, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(null, false, false)]
    [InlineData(false, false, false)]
    [InlineData(true, null, null)]
    [InlineData(null, true, true)]
    public async Task MergingAccounts_OffWins(bool? source, bool? target, bool? expected)
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.TrainingAccesses.ExecuteDeleteAsync();
        }

        s.ActAs(s.Admin);
        foreach (var (user, answer) in new[] { (s.Trainer, source), (s.Stranger, target) })
        {
            if (answer is { } on)
            {
                await s.Access().SetEnabledAsync(user.Id, on);
            }
        }

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(s.Trainer.Id, s.Stranger.Id);

        await using var check = h.CreateContext();
        Assert.Equal(expected, await TrainingGate.AnswerAsync(check, s.Stranger.Id, default));
        Assert.False(await check.TrainingAccesses.AnyAsync(a => a.UserId == s.Trainer.Id));
        if (expected == false)
        {
            Assert.Equal(s.Admin.Id, (await check.TrainingAccesses.SingleAsync()).SwitchedOffByUserId);
        }
    }

    [Fact]
    public async Task AWallsOwner_SwitchedOff_IsOfferedNothing_WhenOpenToEverybody()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.SeedPanelsAsync();
        await s.Consents().SwitchOnAsync(h.WallId, TrainingWallStatement.Version);
        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(h.Owner.Id, false);
        s.Settings.Training.OpenToEverybody = true;
        s.ActAs(h.Owner);

        Assert.Null(await s.WallPhotos().OfferAsync(h.WallId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.WallPhotos().MakeAsync(h.WallId, TrainingScenario.Generation));
        Assert.Equal(0, s.StoredFiles());
    }

    private static async Task<(bool Enabled, bool Decided)> StateOfStrangerAsync(TrainingScenario s)
    {
        var row = Assert.Single(await s.Access().ListUsersAsync("strang"), u => u.UserId == s.Stranger.Id);
        return (row.Enabled, row.Decided);
    }

    private async Task<TrainingAccess> RowAsync(Guid userId)
    {
        await using var db = h.CreateContext();
        return await db.TrainingAccesses.AsNoTracking().SingleAsync(a => a.UserId == userId);
    }
}
