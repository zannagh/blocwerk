// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Demo;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// What could still point at a person after the names are gone: the time somebody climbed, a profile of a handful of
/// ticks, and the EXIF of an old photo. Copied times are cut to one shifted day, an occasional climber folds into the
/// Ghost, and every copied photo is cleaned of its metadata.
/// </summary>
public sealed class DemoWallAnonymityTests
{
    [Fact]
    public async Task CopiedTimes_AreCutToTheDay_AndAllMovedBackByTheSameFewDays()
    {
        using var h = new WallTestHarness();
        var s = await DemoSourceScenario.SeedAsync(h);
        var result = await DemoSourceScenario.CopyAsync(h);

        await using var db = h.CreateContext();
        db.HiddenAccountIds = [];
        var source = await db.Boulders.SingleAsync(b => b.Id == s.Published);
        var main = await db.Boulders.SingleAsync(b => b.WallId == result.WallId && b.Name == "Crimp line");
        var shift = (Day(source.PublishedAt!.Value) - main.PublishedAt!.Value).Days;
        Assert.InRange(shift, DemoDates.MinShiftDays, DemoDates.MaxShiftDays);

        var sourceDays = (await db.Attempts.Where(a => a.BoulderId == s.Published).Select(a => a.Timestamp).ToListAsync())
            .Concat(await db.BoulderRatings.Where(r => r.BoulderId == s.Published).Select(r => r.CreatedAt).ToListAsync())
            .Concat(await db.HoldLinks.Where(l => l.WallId == h.WallId).Select(l => l.CreatedAt).ToListAsync())
            .Append(source.CreatedAt)
            .Select(t => Day(t).AddDays(-shift))
            .ToHashSet();
        var times = (await db.Attempts.Where(a => a.BoulderId == main.Id).Select(a => a.Timestamp).ToListAsync())
            .Concat((await db.BoulderRatings.Where(r => r.BoulderId == main.Id).ToListAsync())
                .SelectMany(r => new[] { r.CreatedAt, r.UpdatedAt }))
            .Concat(await db.HoldLinks.Where(l => l.WallId == result.WallId).Select(l => l.CreatedAt).ToListAsync())
            .Append(main.CreatedAt)
            .ToList();

        Assert.Equal(9, times.Count);
        Assert.All(times, t => Assert.Equal(TimeSpan.Zero, t.UtcDateTime.TimeOfDay));
        Assert.All(times, t => Assert.Contains(t, sourceDays));
    }

    [Fact]
    public void DemoDates_CutToMidnightUtc_AndShiftByTheirDays()
    {
        var dates = new DemoDates(3);

        // 01:30 at +02:00 is still the 9th in UTC.
        Assert.Equal(
            new DateTimeOffset(2026, 3, 6, 0, 0, 0, TimeSpan.Zero),
            dates.Blur(new DateTimeOffset(2026, 3, 10, 1, 30, 0, TimeSpan.FromHours(2))));
        Assert.Null(dates.Blur((DateTimeOffset?)null));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DemoDates(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DemoDates(DemoDates.MaxShiftDays + 1));
    }

    [Fact]
    public async Task AnOccasionalClimber_FoldsIntoTheGhost_AndTheirRatingStaysBehind()
    {
        using var h = new WallTestHarness();
        var s = await DemoSourceScenario.SeedAsync(h);
        await using (var seed = h.CreateContext())
        {
            seed.Attempts.AddRange(
                new Attempt { BoulderId = s.Published, UserId = s.Ben.Id, Type = AttemptType.Attempt },
                new Attempt { BoulderId = s.Published, UserId = s.Ben.Id, Type = AttemptType.Send });
            seed.BoulderRatings.Add(new BoulderRating { BoulderId = s.Published, UserId = s.Ben.Id, Stars = 2 });
            await seed.SaveChangesAsync();
        }

        var result = await DemoSourceScenario.CopyAsync(h);

        await using var db = h.CreateContext();
        db.HiddenAccountIds = [];
        var main = await db.Boulders.SingleAsync(b => b.WallId == result.WallId && b.Name == "Crimp line");
        var attempts = await db.Attempts.Where(a => a.BoulderId == main.Id).ToListAsync();
        Assert.Equal(7, attempts.Count);
        Assert.Equal(2, attempts.Count(a => a.UserId == GhostUser.Id));
        Assert.All(
            attempts.Where(a => a.UserId != GhostUser.Id).GroupBy(a => a.UserId),
            g => Assert.True(g.Count() >= DemoStatsCopy.MinTicks));
        var rating = await db.BoulderRatings.SingleAsync(r => r.BoulderId == main.Id);
        Assert.Equal(4, rating.Stars);
        Assert.Equal(2, result.Pseudonyms);
    }

    [Fact]
    public async Task PhotosWithExifAndGps_ComeOverClean_UnderTheHashOfTheCleanBytes()
    {
        using var h = new WallTestHarness();
        await DemoSourceScenario.SeedAsync(h);
        var jpeg = PrivacyPhotos.GpsJpeg();
        var png = PrivacyPhotos.GpsPng();
        await using (var seed = h.CreateContext())
        {
            var wall = await seed.Walls.SingleAsync(w => w.Id == h.WallId);
            (wall.Photo, wall.PhotoContentType) = (jpeg, "image/jpeg");
            var panel = await seed.WallPanels.SingleAsync(p => p.WallId == h.WallId);
            (panel.Photo, panel.PhotoContentType) = (png, "image/png");
            await seed.SaveChangesAsync();
        }

        var result = await DemoSourceScenario.CopyAsync(h);

        await using var db = h.CreateContext();
        var demo = await db.Walls.SingleAsync(w => w.Id == result.WallId);
        PrivacyPhotos.AssertCleanJpeg(jpeg, demo.Photo!);
        Assert.Equal(SHA256.HashData(demo.Photo!), demo.PhotoSha256);
        var demoPanel = await db.WallPanels.SingleAsync(p => p.WallId == result.WallId);
        PrivacyPhotos.AssertNoLocation(demoPanel.Photo!);
        Assert.Equal(PrivacyPhotos.PngImageData(png), PrivacyPhotos.PngImageData(demoPanel.Photo!));
        Assert.Equal(SHA256.HashData(demoPanel.Photo!), demoPanel.PhotoSha256);
    }

    private static DateTimeOffset Day(DateTimeOffset t) => new(t.UtcDateTime.Date, TimeSpan.Zero);
}
