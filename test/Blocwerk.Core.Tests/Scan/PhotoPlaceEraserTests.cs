// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using System.Text;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Tests.Scan.Runners;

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

        Assert.True(PhotoPlaceEraser.Erase(photo));

        Assert.Equal(size, photo.Length);
        Assert.Equal(lens, ExifCameraReader.Read(photo));
        Assert.False(Has(photo, ExifJpeg.GpsLatitudeBytes));
        Assert.False(Has(photo, Encoding.ASCII.GetBytes("GPSLatitude")));
        Assert.False(Has(photo, Encoding.ASCII.GetBytes("shot at home")));
        Assert.True(photo.AsSpan().EndsWith(Pixels.AsSpan(2)));
        Assert.False(PhotoPlaceEraser.Erase(photo));
    }

    [Fact]
    public void AHeic_LosesEveryGpsBlockAndItsXmp_AndKeepsTheRest()
    {
        var xmp = Encoding.ASCII.GetBytes("<x:xmpmeta><exif:GPSLatitude>48,8.5N</exif:GPSLatitude></x:xmpmeta>");
        byte[] ftyp = [0, 0, 0, 0x18, .. "ftypheic"u8, 0, 0, 0, 0, .. "mif1heic"u8];
        byte[] photo = [.. ftyp, .. LittleTiff(48), 7, 7, 7, .. xmp, 8, 8, .. LittleTiff(49), 9, 9];
        var second = ftyp.Length + LittleTiff(48).Length + 3 + xmp.Length + 2;
        var size = photo.Length;

        Assert.True(PhotoPlaceEraser.Erase(photo));

        Assert.Equal(size, photo.Length);
        Assert.False(Has(photo, Latitude(48)) || Has(photo, Latitude(49)) || Has(photo, Encoding.ASCII.GetBytes("GPSLatitude")));
        Assert.Equal(ftyp, photo[..ftyp.Length]);
        Assert.Equal(0x0112, BinaryPrimitives.ReadUInt16LittleEndian(photo.AsSpan(second + 10)));
        Assert.Equal([9, 9], photo[^2..]);
        Assert.False(PhotoPlaceEraser.Erase(photo));
    }

    [Fact]
    public void BytesThatOnlyLookLikeExif_StayAsTheyAre()
    {
        byte[] cut = [1, 2, .. "II*\0"u8, 0xFF, 0xFF, 0xFF, 0x7F, 5];
        byte[] end = [1, 2, .. "MM\0*"u8];

        Assert.False(PhotoPlaceEraser.Erase(cut));
        Assert.False(PhotoPlaceEraser.Erase(end));
        Assert.Equal([1, 2, .. "II*\0"u8, 0xFF, 0xFF, 0xFF, 0x7F, 5], cut);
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

    private static byte[] Latitude(uint degrees) => [.. U32(degrees), .. U32(1), .. U32(8), .. U32(1), .. U32(3071), .. U32(100)];

    /// <summary>A little-endian EXIF block: an orientation, and a GPS block whose latitude lies behind it.</summary>
    private static byte[] LittleTiff(uint degrees) =>
    [
        .. "II*\0"u8, .. U32(8),
        .. U16(2), .. Entry(0x0112, 3, 1, 1), .. Entry(0x8825, 4, 1, 38), .. U32(0),
        .. U16(2), .. Entry(1, 2, 2, 'N'), .. Entry(2, 5, 3, 68), .. U32(0),
        .. Latitude(degrees),
    ];

    private static byte[] Entry(ushort tag, ushort type, uint count, uint value) => [.. U16(tag), .. U16(type), .. U32(count), .. U32(value)];

    private static byte[] U16(ushort value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] U32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }
}
