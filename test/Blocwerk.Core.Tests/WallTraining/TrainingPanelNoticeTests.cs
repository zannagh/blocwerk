// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.WallTraining.Walls;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>The crop dialogue's line: only for an admin of the wall, and only where the panel has a training photo.</summary>
public sealed class TrainingPanelNoticeTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task SaysSo_OnlyWhereThePanelHasATrainingPhoto()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.SeedPanelsAsync();
        Assert.False(await Notice(s.Harness.Owner.Id).HasTrainingPhotoAsync(h.WallId, s.LeftPanel));

        await s.Consents().SwitchOnAsync(h.WallId, TrainingWallStatement.Version);
        await s.WallPhotos().MakeAsync(h.WallId, TrainingScenario.Generation);

        Assert.True(await Notice(s.Harness.Owner.Id).HasTrainingPhotoAsync(h.WallId, s.LeftPanel));
        Assert.False(await Notice(s.Stranger.Id).HasTrainingPhotoAsync(h.WallId, s.LeftPanel));

        await s.Consents().SwitchOffAsync(h.WallId);
        Assert.False(await Notice(s.Harness.Owner.Id).HasTrainingPhotoAsync(h.WallId, s.LeftPanel));
    }

    private TrainingPanelNotice Notice(Guid userId)
    {
        var current = Substitute.For<ICurrentUserService>();
        using var db = h.CreateContext();
        current.GetCurrentUserAsync().Returns(db.Users.Single(u => u.Id == userId));
        return new TrainingPanelNotice(h.DbContextFactory, current);
    }
}
