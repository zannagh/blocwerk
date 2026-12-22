// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Tests.Scan.Runners;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>A scan's photo loses the place it was taken at, and nothing else: size, pixels and lens stay.</summary>
public class PhotoPlaceEraserTests
{
    private static readonly byte[] Pixels = [0xFF, 0xD8, 0xFF, 0xDA, 0x00, 0x02, 0x11, 0x22, 0x33, 0xFF, 0xD9];

    [Fact]
    public void AJpeg_LosesGpsXmpAndComment_AndKeepsSizeAndLens()
    {
        var photo = ExifJpeg.Build(Pixels);
        var lens = ExifCameraReader.Read(photo);
        var size = photo.Length;

        Assert.Equal(PhotoPlaceResult.Erased, PhotoPlaceEraser.Erase(photo));

        Assert.Equal(size, photo.Length);
        Assert.Equal(lens, ExifCameraReader.Read(photo));
        Assert.False(Has(photo, ExifJpeg.GpsLatitudeBytes));
        Assert.False(Has(photo, Encoding.ASCII.GetBytes("GPSLatitude")));
        Assert.False(Has(photo, Encoding.ASCII.GetBytes("shot at home")));
        Assert.True(photo.AsSpan().EndsWith(Pixels.AsSpan(2)));
        Assert.Equal(PhotoPlaceResult.Clean, PhotoPlaceEraser.Erase(photo));
    }

    [Fact]
    public void WhatStandsBehindAJpegsPicture_IsErased_AndItsColourProfileStays()
    {
        var colours = IccProfile.Build(("wtpt", IccProfile.Colours));
        colours.AsSpan(84, 16).Clear(); // Without a checksum there is nothing in it to erase.
        byte[] profile = [0xFF, 0xE2, 0, (byte)(16 + colours.Length), .. "ICC_PROFILE\0"u8, 1, 1, .. colours];
        byte[] other = [0xFF, 0xEB, 0, 8, .. "a home"u8];
        byte[] picture = [0xFF, 0xD8, .. profile, .. other, .. Pixels.AsSpan(2)];
        byte[] photo = [.. picture, .. "ftypmp42 +48.1+011.5/"u8];

        Assert.Equal(PhotoPlaceResult.Erased, PhotoPlaceEraser.Erase(photo));

        Assert.Equal(new byte[21], photo[picture.Length..]);
        Assert.True(Has(photo, profile));
        Assert.False(Has(photo, "a home"u8.ToArray()));
        Assert.True(photo.AsSpan(0, picture.Length).EndsWith(Pixels.AsSpan(2)));
    }

    [Theory]
    [MemberData(nameof(Unreadable))]
    public void WhatCannotBeReadToTheEnd_IsNeverCalledClean(string what, byte[] photo)
    {
        Assert.NotEmpty(what);
        Assert.Equal(PhotoPlaceResult.Unreadable, PhotoPlaceEraser.Erase(photo));
    }

    public static TheoryData<string, byte[]> Unreadable() => new()
    {
        { "a JPEG without its end", ExifJpeg.Build(Pixels)[..^2] },
        { "a PNG", [.. CapturePhotoFormat.PngSignature, 0, 0, 0, 0] },
        { "a TIFF", GpsTiff.Build(48) },
        { "nothing", [] },
    };

    [Fact]
    public async Task AScanWithAPhotoThatCannotBeRead_IsNotSent_AndTheJobSaysWhichPhoto()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, _) = await f.AddRunnerAsync("pc", walls: h.WallId);
        await ScanJobSeed.CanProcessScansAsync(h, runner);
        var photo = ExifJpeg.Build(Pixels)[..^2];
        var job = await ScanJobSeed.AddAsync(f, h.WallId, photo: ("photos/IMG_7.JPG", photo));
        Assert.NotNull(await f.Queue.ClaimAsync(runner, TimeSpan.Zero, null, CancellationToken.None));

        var (_, path, _) = await f.Queue.ScanFileForRunnerAsync(runner, job.Id, ScanJobSeed.Video, CancellationToken.None);
        var (outcome, listing) = await f.Queue.ScanListingForRunnerAsync(runner, job.Id, CancellationToken.None);

        await using var db = h.CreateContext();
        var ended = await db.GpuJobs.SingleAsync(j => j.Id == job.Id);
        Assert.Null(path);
        Assert.Null(listing);
        Assert.NotEqual(RunnerJobOutcome.Ok, outcome);
        Assert.Equal(GpuJobStatus.Failed, ended.Status);
        Assert.StartsWith("Photo 1 of the scan (IMG_7.JPG) cannot be read", ended.Error);
        Assert.Equal(photo, await File.ReadAllBytesAsync(new ScanStorage(f.Files).FilePath(job.CaptureId, "photos/IMG_7.JPG")));
    }

    [Fact]
    public async Task ARunnerLearnsWhichOldScansAreStillNeeded()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, _) = await f.AddRunnerAsync("pc", walls: h.WallId);
        await ScanJobSeed.CanProcessScansAsync(h, runner);
        var over = await ScanJobSeed.AddAsync(f, h.WallId);
        Assert.NotNull(await f.Queue.ClaimAsync(runner, TimeSpan.Zero, null, CancellationToken.None));
        Guid[] asked = [over.CaptureId, Guid.NewGuid()];
        Assert.Equal([over.CaptureId], await f.Queue.WaitingScansAsync(asked, CancellationToken.None));

        await f.Queue.FailAsync(runner, over.Id, new RunnerFailure("a bad scan", Retryable: false), CancellationToken.None);
        var queued = await ScanJobSeed.AddAsync(f, h.WallId);

        Assert.Equal([queued.CaptureId], await f.Queue.WaitingScansAsync([.. asked, queued.CaptureId], CancellationToken.None));
    }

    [Fact]
    public async Task ARunner_GetsAScansPhotoWithoutItsPlace_WithTheHashOfWhatItGets()
    {
        const string name = "photos/p01.jpg";
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, _) = await f.AddRunnerAsync("pc", walls: h.WallId);
        await ScanJobSeed.CanProcessScansAsync(h, runner);
        var photo = ExifJpeg.Build(Pixels);
        var uploaded = ScanJobSeed.Sha(photo);
        var job = await ScanJobSeed.AddAsync(f, h.WallId, photo: (name, photo));
        Assert.NotNull(await f.Queue.ClaimAsync(runner, TimeSpan.Zero, null, CancellationToken.None));

        var (_, listing) = await f.Queue.ScanListingForRunnerAsync(runner, job.Id, CancellationToken.None);
        var (outcome, path, sha) = await f.Queue.ScanFileForRunnerAsync(runner, job.Id, name, CancellationToken.None);

        var sent = await File.ReadAllBytesAsync(path!);
        var listed = listing!.Files.Single(x => x.Name == name);
        Assert.Equal(RunnerJobOutcome.Ok, outcome);
        Assert.False(Has(sent, ExifJpeg.GpsLatitudeBytes));
        Assert.Equal((photo.Length, ScanJobSeed.Sha(sent), ScanJobSeed.Sha(sent)), ((int)listed.Bytes, listed.Sha256, sha));
        Assert.NotEqual(uploaded, sha);
        Assert.Equal(ScanJobSeed.Sha(ScanJobSeed.Files[ScanJobSeed.Video]), listing.Files.Single(x => x.Name == ScanJobSeed.Video).Sha256);
    }

    private static bool Has(byte[] file, byte[] what) => file.AsSpan().IndexOf(what) >= 0;
}
