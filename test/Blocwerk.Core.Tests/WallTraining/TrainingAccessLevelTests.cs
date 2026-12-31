// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Blocwerk.Web.Components.Pages.Administration;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Who the instance is open to: stored, chosen by an administrator, and never a way back for who is switched off.</summary>
public sealed class TrainingAccessLevelTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Theory]
    [InlineData(null, TrainingAccessLevel.Everybody)]
    [InlineData("", TrainingAccessLevel.Everybody)]
    [InlineData("true", TrainingAccessLevel.Everybody)]
    [InlineData("false", TrainingAccessLevel.Named)]
    [InlineData("flase", TrainingAccessLevel.Named)]
    public void TheConfiguration_DecidesOnlyTheDefault(string? value, TrainingAccessLevel level) =>
        Assert.Equal(level, new TrainingSettings { OpenToEverybody = TrainingSettings.ParseOpenToEverybody(value) }.DefaultAccess);

    [Theory]
    [InlineData(TrainingAccessLevel.Everybody, true)]
    [InlineData(TrainingAccessLevel.SignedIn, true)]
    [InlineData(TrainingAccessLevel.Named, false)]
    public async Task TheAdministratorsChoice_WinsOverTheConfiguration(TrainingAccessLevel level, bool strangerIsIn)
    {
        using var s = await TrainingScenario.SeedAsync(h);
        s.Settings.Training.OpenToEverybody = !strangerIsIn;
        s.ActAs(s.Admin);
        await s.Access().SetLevelAsync(TrainingAccessLevel.SignedIn);
        await s.Access().SetLevelAsync(level);
        Assert.Equal(level, await s.Access().LevelAsync());

        s.ActAs(s.Stranger);
        Assert.Equal(strangerIsIn, (await s.Access().MineAsync()).Enabled);
        s.ActAs(s.Trainer);
        Assert.True((await s.Access().MineAsync()).Enabled);

        await using var db = h.CreateContext();
        Assert.Equal(s.Admin.Id, (await db.TrainingInstanceSettings.SingleAsync()).SetByUserId);
    }

    [Theory]
    [InlineData(TrainingAccessLevel.Everybody)]
    [InlineData(TrainingAccessLevel.SignedIn)]
    [InlineData(TrainingAccessLevel.Named)]
    public async Task SwitchedOff_StaysOff_AtEveryLevel(TrainingAccessLevel level)
    {
        using var s = await TrainingScenario.SeedAsync(h);
        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(s.Trainer.Id, false);
        await s.Access().SetLevelAsync(level);
        var row = Assert.Single(await s.Access().ListUsersAsync(null));
        Assert.Equal("switched off", WallTrainingUsersPanel.StateText(row, level));

        s.ActAs(s.Trainer);
        Assert.False((await s.Access().MineAsync()).Enabled);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Projects().CreateAsync(DrawnPhoto.Jpeg()));
    }

    [Fact]
    public async Task OnlyAnAdministrator_ReadsOrChangesTheLevel()
    {
        using var s = await TrainingScenario.SeedAsync(h);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Access().LevelAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Access().SetLevelAsync(TrainingAccessLevel.Everybody));
        await using var db = h.CreateContext();
        Assert.Empty(await db.TrainingInstanceSettings.ToListAsync());
    }

    [Fact]
    public void TheList_SaysWhySomebodyIsOn()
    {
        var byServer = new TrainingUserRow(Guid.NewGuid(), "a", true, false, 0);

        Assert.Equal("on (open to everybody)", WallTrainingUsersPanel.StateText(byServer, TrainingAccessLevel.Everybody));
        Assert.Equal("on (open to signed-in people)", WallTrainingUsersPanel.StateText(byServer, TrainingAccessLevel.SignedIn));
        Assert.Equal("on (switched on)", WallTrainingUsersPanel.StateText(byServer with { Decided = true }, TrainingAccessLevel.Named));
        Assert.Equal("off (not named)", WallTrainingUsersPanel.StateText(byServer with { Enabled = false }, TrainingAccessLevel.Named));
    }
}
