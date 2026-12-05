// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>What an upload becomes, and what is refused.</summary>
public sealed class TrainingUploadTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task AStoredPhoto_IsUpright_AndCarriesNoMetadata()
    {
        using var s = await TrainingScenario.SeedAsync(h);

        // The fixture's EXIF says "turn a quarter" and carries a location, XMP and a comment.
        var id = await s.Projects().CreateAsync(ExifJpeg.Build(DrawnPhoto.Jpeg(1, 1200, 900)));

        var project = (await s.Projects().GetAsync(id))!.Project;
        Assert.Equal((900, 1200), (project.ImageWidth, project.ImageHeight));
        foreach (var name in new[] { project.ImageFile, project.PreviewFile })
        {
            var bytes = (await s.Store.Files.ReadAsync(name, CancellationToken.None))!;
            Assert.Equal(bytes, ImageMetadataStripper.Strip(bytes));
            Assert.Equal(-1, bytes.AsSpan().IndexOf("Exif"u8));
            Assert.Equal(-1, bytes.AsSpan().IndexOf("ICC_PROFILE"u8));
            Assert.Equal(-1, bytes.AsSpan().IndexOf("shot at home"u8));
            using var codec = SKCodec.Create(new MemoryStream(bytes));
            Assert.Equal(900, codec!.Info.Width);
        }

        Assert.Equal(project.StoredBytes, s.Store.Files.ListFiles().Sum(f => new FileInfo(s.Store.Files.ResolvePhysicalPath(f.Name)!).Length));
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Webp)]
    public async Task PngAndWebp_AreStoredAsJpeg(SKEncodedImageFormat format)
    {
        using var s = await TrainingScenario.SeedAsync(h);

        var id = await s.Projects().CreateAsync(DrawnPhoto.Encode(4, 1000, 800, format));

        var project = (await s.Projects().GetAsync(id))!.Project;
        var bytes = (await s.Store.Files.ReadAsync(project.ImageFile, CancellationToken.None))!;
        Assert.Equal(CapturePhotoKind.Jpeg, CapturePhotoFormat.Sniff(bytes));
    }

    [Fact]
    public async Task WhatIsNotAUsablePhoto_IsRefused_AndNothingStays()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var uploads = new[]
        {
            Array.Empty<byte>(),
            "GIF89a not a photo"u8.ToArray(),
            HostileImages.PngClaiming(20000, 20000),
            HostileImages.PngClaiming(2000, 2000),
            DrawnPhoto.Jpeg(1, 1200, 799),
        };

        foreach (var upload in uploads)
        {
            await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Projects().CreateAsync(upload));
        }

        Assert.Equal(0, s.StoredFiles());
        Assert.Empty(await s.Projects().ListAsync());
    }

    [Fact]
    public async Task TheSamePhotoTwice_IsRefused_ASimilarOneIsPointedOut_ToItsOwnerOnly()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var first = await s.Projects().CreateAsync(DrawnPhoto.Jpeg(7));

        var again = await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Projects().CreateAsync(DrawnPhoto.Jpeg(7)));
        var smaller = await s.Projects().CreateAsync(DrawnPhoto.Jpeg(7, 1100, 825));
        var different = await s.Projects().CreateAsync(DrawnPhoto.Jpeg(99));

        Assert.Contains("already uploaded", again.Message);
        Assert.Equal([first], (await s.Projects().GetAsync(smaller))!.Similar.Select(p => p.Id));
        Assert.Empty((await s.Projects().GetAsync(different))!.Similar);

        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(s.Stranger.Id, true);
        s.ActAs(s.Stranger);
        var theirs = await s.Projects().CreateAsync(DrawnPhoto.Jpeg(7));
        Assert.Empty((await s.Projects().GetAsync(theirs))!.Similar);
    }

    [Fact]
    public void AMirroredPhoto_CountsAsSimilar()
    {
        using var original = SKBitmap.Decode(DrawnPhoto.Jpeg(11));
        using var mirrored = new SKBitmap(original.Width, original.Height);
        using (var canvas = new SKCanvas(mirrored))
        {
            canvas.Scale(-1, 1, original.Width / 2f, 0);
            canvas.DrawBitmap(original, 0, 0);
        }

        var a = PerceptualHash.Of(original);
        var b = PerceptualHash.Of(mirrored);

        Assert.True(PerceptualHash.Similar(a.Hash, b.Hash, b.Mirrored));
        Assert.False(PerceptualHash.Distance(a.Hash, b.Hash) <= PerceptualHash.SimilarBits);
    }

    [Fact]
    public async Task TheQuota_CountsProjectsAndBytes()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        s.Settings.Training.MaxProjectsPerUser = 1;
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg(1));

        await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Projects().CreateAsync(DrawnPhoto.Jpeg(2)));
        await s.Projects().DeleteAsync(id);
        s.Settings.Training.QuotaBytes = 1000;
        await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Projects().CreateAsync(DrawnPhoto.Jpeg(2)));
        Assert.Equal(0, s.StoredFiles());
    }

    [Theory]
    [InlineData(TrainingSource.NotStated, null, null, null, null, true, false)]
    [InlineData(TrainingSource.OwnPhoto, null, null, null, null, false, false)]
    [InlineData(TrainingSource.OwnPhoto, null, null, null, null, true, true)]
    [InlineData(TrainingSource.Permission, " ", null, null, null, true, false)]
    [InlineData(TrainingSource.Permission, "The gym", null, null, null, true, true)]
    [InlineData(TrainingSource.OpenLicence, null, "CC BY-NC", "text", "A", true, false)]
    [InlineData(TrainingSource.OpenLicence, null, "CC BY", null, "A", true, false)]
    [InlineData(TrainingSource.OpenLicence, null, "CC BY", "text", null, true, false)]
    [InlineData(TrainingSource.OpenLicence, null, "CC BY", "text", "A", true, true)]
    [InlineData(TrainingSource.Other, null, null, null, null, true, false)]
    public async Task TheSource_IsStoredOnlyWhenComplete(
        TrainingSource source, string? detail, string? licence, string? text, string? author, bool accepted, bool complete)
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var rights = new TrainingRights(source, detail, licence, text, author, accepted);

        var refused = await Record.ExceptionAsync(() => s.Projects().SaveRightsAsync(id, rights));

        Assert.Equal(complete, refused is null);
        await using var db = h.CreateContext();
        var stored = await db.TrainingProjects.SingleAsync();
        Assert.Equal(complete ? source : TrainingSource.NotStated, stored.Source);
        Assert.Equal(complete ? TrainingStatement.Version : null, stored.StatementVersion);
    }
}
