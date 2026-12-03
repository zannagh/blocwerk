// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Who reaches Wall Training: nobody until switched on, only ever one's own projects.</summary>
public sealed class TrainingAccessTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task AUserNotSwitchedOn_CannotUpload_AndSeesNothing()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        s.ActAs(s.Stranger);

        Assert.False((await s.Access().MineAsync()).Visible);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Projects().CreateAsync(DrawnPhoto.Jpeg()));
        Assert.Empty(await s.Projects().ListAsync());
        Assert.Equal(0, s.StoredFiles());
    }

    [Fact]
    public async Task AnotherUser_EvenSwitchedOn_OrAnAdministrator_CannotTouchAProject()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(s.Stranger.Id, true);

        foreach (var other in new[] { s.Stranger, s.Admin })
        {
            s.ActAs(other);
            var service = s.Projects();
            Assert.Null(await service.GetAsync(id));
            Assert.Null(await service.PreviewPathAsync(id));
            Assert.Empty(await service.ListAsync());
            Assert.False(await service.DeleteAsync(id));
        }

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Projects().SaveRightsAsync(id, Own()));
        s.ActAs(s.Stranger);
        Assert.False(await s.Projects().RenameAsync(id, "mine now"));
        Assert.Equal(2, s.StoredFiles());
    }

    [Fact]
    public async Task ASwitchedOffUser_MayStillSeeAndDelete_ButNotAddOrChange()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(s.Trainer.Id, false);
        s.ActAs(s.Trainer);

        Assert.Equal(new TrainingEntry(false, true), await s.Access().MineAsync());
        Assert.NotNull(await s.Projects().GetAsync(id));
        Assert.NotNull(await s.Projects().PreviewPathAsync(id));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Projects().CreateAsync(DrawnPhoto.Jpeg(2)));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Projects().RenameAsync(id, "x"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Projects().SaveRightsAsync(id, Own()));
        Assert.True(await s.Projects().DeleteAsync(id));
        Assert.Equal(0, s.StoredFiles());
    }

    [Fact]
    public async Task ATablet_AVisitorLink_AndAKey_AreRefused_ForASwitchedOnAccountToo()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var gates = new[]
        {
            s.Gate(TrainingScenario.Kiosk(h.WallId)),
            s.Gate(TrainingScenario.Visitor(h.WallId)),
            s.Gate(apiKey: TrainingScenario.ApiKey()),
        };

        foreach (var gate in gates)
        {
            await AssertRefusedAsync(() => s.Projects(gate).ListAsync());
            await AssertRefusedAsync(() => s.Projects(gate).GetAsync(id));
            await AssertRefusedAsync(() => s.Projects(gate).CreateAsync(DrawnPhoto.Jpeg(3)));
            await AssertRefusedAsync(() => s.Projects(gate).DeleteAsync(id));
            Assert.False((await s.Access(gate).MineAsync()).Visible);
            s.ActAs(s.Admin);
            await AssertRefusedAsync(() => s.Access(gate).SetEnabledAsync(s.Stranger.Id, true));
            await AssertRefusedAsync(() => s.Access(gate).ListUsersAsync(null));
            s.ActAs(s.Trainer);
        }

        Assert.Equal(2, s.StoredFiles());
    }

    [Fact]
    public async Task OnlyAnAdministrator_SwitchesUsers()
    {
        using var s = await TrainingScenario.SeedAsync(h);

        // The wall's owner and a switched-on user are not administrators of the installation.
        foreach (var user in new[] { s.Trainer, h.Owner })
        {
            s.ActAs(user);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Access().SetEnabledAsync(s.Stranger.Id, true));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Access().ListUsersAsync("stranger"));
        }

        s.ActAs(s.Admin);
        Assert.Equal([s.Trainer.Id], (await s.Access().ListUsersAsync(null)).Select(u => u.UserId));
        var found = await s.Access().ListUsersAsync("strang");
        Assert.Contains(found, u => u.UserId == s.Stranger.Id && !u.Enabled);
    }

    [Fact]
    public async Task AHiddenAccount_CanBeSwitchedOn_AndItsProjectsCountNowhere()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        h.DbContextFactory.HiddenAccountIds = [s.Trainer.Id];

        Assert.Single(await s.Projects().ListAsync());
        s.ActAs(s.Admin);
        var row = Assert.Single(await s.Access().ListUsersAsync(null));
        Assert.True(row.Hidden);
        Assert.Equal(0, row.Projects);
    }

    private static TrainingRights Own() => new(Core.Enums.TrainingSource.OwnPhoto, null, null, null, null, true);

    private static async Task AssertRefusedAsync(Func<Task> call)
    {
        var refused = await Record.ExceptionAsync(call);
        Assert.True(
            refused is UnauthorizedAccessException or KioskRestrictedException or ApiKeySessionRestrictedException,
            $"Not refused: {refused?.GetType().Name ?? "it ran"}");
    }
}
