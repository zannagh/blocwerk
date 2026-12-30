// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.WallTraining.Walls;
using Microsoft.EntityFrameworkCore;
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

    [Fact]
    public async Task SaysSo_ForTheSamePictureUnderALaterPanel()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.MadeAsync();
        var later = Guid.NewGuid();
        await using (var db = h.CreateContext())
        {
            var left = await db.WallPanels.AsNoTracking().SingleAsync(p => p.Id == s.LeftPanel);
            db.WallPanels.Add(new WallPanel
            {
                Id = later, WallId = h.WallId, Col = 0, Generation = TrainingScenario.Generation + 1,
                Photo = left.Photo, PhotoContentType = left.PhotoContentType,
            });
            await db.SaveChangesAsync();
        }

        Assert.True(await Notice(s.Harness.Owner.Id).HasTrainingPhotoAsync(h.WallId, later));
    }

    private TrainingPanelNotice Notice(Guid userId)
    {
        var current = Substitute.For<ICurrentUserService>();
        using var db = h.CreateContext();
        current.GetCurrentUserAsync().Returns(db.Users.Single(u => u.Id == userId));
        return new TrainingPanelNotice(h.DbContextFactory, current);
    }
}
