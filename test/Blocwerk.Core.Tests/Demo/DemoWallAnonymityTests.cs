// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Demo;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// What could still point at a person after the names are gone: the time somebody climbed, a profile of a handful of
/// ticks, and the EXIF of an old photo. Copied times are cut to one shifted day (see <c>DemoDayShiftTests</c>), occasional
/// climbers get no profile (see <c>DemoClimberFoldTests</c>), and every copied photo is cleaned of its metadata.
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

    [Theory]
    [InlineData("image/jpeg")]
    [InlineData("image/png")]
    public async Task APhotoWithExifAndGps_ComesOverClean_UnderTheHashOfTheCleanBytes(string type)
    {
        using var h = new WallTestHarness();
        await DemoSourceScenario.SeedAsync(h);
        var jpeg = type == "image/jpeg";
        var photo = jpeg ? PrivacyPhotos.GpsJpeg() : PrivacyPhotos.GpsPng();
        await using (var seed = h.CreateContext())
        {
            var panel = await seed.WallPanels.SingleAsync(p => p.WallId == h.WallId);
            (panel.Photo, panel.PhotoContentType) = (photo, type);
            await seed.SaveChangesAsync();
        }

        var result = await DemoSourceScenario.CopyAsync(h);

        await using var db = h.CreateContext();
        var demo = await db.Walls.SingleAsync(w => w.Id == result.WallId);
        var demoPanel = await db.WallPanels.SingleAsync(p => p.WallId == result.WallId);
        PrivacyPhotos.AssertNoLocation(demoPanel.Photo!);
        if (jpeg)
        {
            PrivacyPhotos.AssertCleanJpeg(photo, demoPanel.Photo!);
        }
        else
        {
            Assert.Equal(PrivacyPhotos.PngImageData(photo), PrivacyPhotos.PngImageData(demoPanel.Photo!));
        }

        Assert.Equal(SHA256.HashData(demoPanel.Photo!), demoPanel.PhotoSha256);
        Assert.Equal(demoPanel.Photo, demo.Photo);
        Assert.Equal(type, demo.PhotoContentType);
        Assert.Equal(demoPanel.PhotoSha256, demo.PhotoSha256);
    }

    [Fact]
    public async Task APhotoInAFormatTheSanitizerDoesNotClean_IsNotCopied()
    {
        using var h = new WallTestHarness();
        await DemoSourceScenario.SeedAsync(h);
        await using (var seed = h.CreateContext())
        {
            var wall = await seed.Walls.SingleAsync(w => w.Id == h.WallId);
            (wall.Photo, wall.PhotoContentType) = ("GIF89a\u0001\u0000"u8.ToArray(), "image/gif");
            var panel = await seed.WallPanels.SingleAsync(p => p.WallId == h.WallId);
            (panel.Photo, panel.PhotoContentType) = ([9, 8, 7], "image/jpeg");
            await seed.SaveChangesAsync();
        }

        var result = await DemoSourceScenario.CopyAsync(h);

        await using var db = h.CreateContext();
        var demo = await db.Walls.SingleAsync(w => w.Id == result.WallId);
        Assert.Equal((null, null), (demo.Photo, demo.PhotoContentType));
        var demoPanel = await db.WallPanels.SingleAsync(p => p.WallId == result.WallId);
        Assert.Equal((null, null), (demoPanel.Photo, demoPanel.PhotoContentType));
    }

    private static DateTimeOffset Day(DateTimeOffset t) => new(t.UtcDateTime.Date, TimeSpan.Zero);
}
