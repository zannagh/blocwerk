// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>
/// The place is erased only inside its own data: the cleaned photo replaces the stored one, so a damaged file's wrong length
/// must never reach the picture behind it. Either only the place goes, or nothing at all is written.
/// </summary>
public class PhotoPlaceRangesTests
{
    private const string Packet = "<x:xmpmeta><exif:GPSLatitude>48,8.5N</exif:GPSLatitude></x:xmpmeta>";

    private static readonly byte[] JpegPicture = [0xFF, 0xDA, 0x00, 0x02, 0x11, 0x22, 0x33, 0xFF, 0xD9];

    [Fact]
    public void AHeic_LosesEveryPlace_AndNothingElse()
    {
        var photo = HeicFile.Build((HeicFile.Xmp, Text(Packet), 0), HeicFile.Exif(GpsTiff.Build(48)), HeicFile.Exif(GpsTiff.WithTwoPlaces(49, 50)));
        var size = photo.Length;

        Assert.Equal(PhotoPlaceResult.Erased, PhotoPlaceEraser.Erase(photo));

        Assert.Equal(size, photo.Length);
        Assert.All(new uint[] { 48, 49, 50 }, degrees => Assert.False(Has(photo, GpsTiff.Latitude(degrees))));
        Assert.False(Has(photo, Text("GPSLatitude")));
        Assert.True(Has(photo, GpsTiff.FocalLength));
        Assert.True(photo.AsSpan().EndsWith(HeicFile.Picture));
        Assert.Equal(PhotoPlaceResult.Clean, PhotoPlaceEraser.Erase(photo));
    }

    [Theory]
    [InlineData("\uFEFF<x:xmpmeta>48</x:xmpmeta>\n  \0")]
    [InlineData("<r:RDF xmlns:r='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>48</r:RDF>")]
    [InlineData("<rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>48,8.5N</rdf:RDF>")]
    public void AnXmpItem_GoesWhole_WhateverIsInIt(string packet)
    {
        var photo = HeicFile.Build((HeicFile.Xmp, Text(packet), 0), (HeicFile.Xmp, Text(Packet), 0));

        Assert.Equal(PhotoPlaceResult.Erased, PhotoPlaceEraser.Erase(photo));

        Assert.False(Has(photo, Text("48")) || Has(photo, Text("xmpmeta")));
        Assert.True(photo.AsSpan().EndsWith(HeicFile.Picture));
    }

    [Fact]
    public void APhotoWithoutMetadata_IsClean()
    {
        // The picture holds bytes that look like EXIF by chance.
        var photo = HeicFile.Build([.. HeicFile.Picture, .. "II*\0"u8, 0xFF, 0xFF, 0xFF, 0x7F, 5, .. "MM\0*"u8, 7]);
        var before = photo.ToArray();

        Assert.Equal(PhotoPlaceResult.Clean, PhotoPlaceEraser.Erase(photo));
        Assert.Equal(before, photo);
    }

    [Theory]
    [MemberData(nameof(Damaged))]
    public void WhatDoesNotFit_IsUnreadable_AndNotOneByteIsWritten(string what, byte[] photo)
    {
        Assert.NotEmpty(what);
        var before = photo.ToArray();

        Assert.Equal(PhotoPlaceResult.Unreadable, PhotoPlaceEraser.Erase(photo));

        Assert.Equal(before, photo);
    }

    public static TheoryData<string, byte[]> Damaged()
    {
        var tooLong = GpsTiff.Build(48, fractions: 9);
        return new()
        {
            { "HEIC: a GPS value that runs into the picture", HeicFile.Build(HeicFile.Exif(tooLong)) },
            { "HEIC: a GPS value over the focal length", HeicFile.Build(HeicFile.Exif(GpsTiff.Build(48, fractions: 4))) },
            { "HEIC: a GPS value over the first block", HeicFile.Build(HeicFile.Exif(GpsTiff.Build(48, latitudeAt: 10))) },
            { "HEIC: a GPS value over its own block", HeicFile.Build(HeicFile.Exif(GpsTiff.Build(48, latitudeAt: 52))) },
            { "HEIC: a GPS value of an unknown type", HeicFile.Build(HeicFile.Exif(GpsTiff.Build(48, type: 99))) },
            { "HEIC: a GPS block over the first block", HeicFile.Build(HeicFile.Exif(GpsTiff.Build(48, gpsAt: 8))) },
            { "HEIC: a GPS block in the picture", HeicFile.Build(HeicFile.Exif(GpsTiff.Build(48, gpsAt: 150))) },
            { "HEIC: an EXIF item that runs into the picture", HeicFile.Build(HeicFile.Exif(tooLong, tooLong: 100)) },
            { "HEIC: an XMP item that runs into the picture", HeicFile.Build((HeicFile.Xmp, Text(Packet), 50)) },
            { "HEIC: an XMP item that runs into the EXIF", HeicFile.Build((HeicFile.Xmp, Text(Packet), 20), HeicFile.Exif(GpsTiff.Build(48))) },
            { "HEIC: an XMP item that starts in the picture's box", ChangeIndex(HeicFile.Build((HeicFile.Xmp, Text(Packet), 0)), Text(Packet), 3, -8) },
            { "HEIC: an XMP item that ends too early", HeicFile.Build((HeicFile.Xmp, Text(Packet), -20)) },
            { "HEIC: XMP without its end", HeicFile.Build((HeicFile.Xmp, Text("<x:xmpmeta> cut"), 0)) },
            { "HEIC: too long XMP, and a picture that runs out of the file", ChangeIndex(HeicFile.Build((HeicFile.Xmp, Text(Packet), 50)), HeicFile.Picture, 6, 0x10) },
            { "HEIC: too long XMP, and a picture missing in the item list", OneItemLess(HeicFile.Build((HeicFile.Xmp, Text(Packet), 50))) },
            { "HEIC: XMP the index does not name, twice", HeicFile.Build([.. Text("<x:xmpmeta> cut"), .. HeicFile.Picture, .. Text(Packet)]) },
            { "HEIC: EXIF the index does not name", HeicFile.Build([.. "Exif\0\0"u8, .. GpsTiff.Build(48), .. HeicFile.Picture]) },
            { "HEIC: a damaged EXIF header", HeicFile.Build(HeicFile.Exif([.. "IX*\0"u8, .. GpsTiff.Build(48).AsSpan(4)])) },
            { "HEIC: too long EXIF, and a picture missing in the item list", OneItemLess(HeicFile.Build(HeicFile.Exif(GpsTiff.Build(48), tooLong: 50))) },
            { "HEIC: too long EXIF, and a picture with a wrong place", ChangeIndex(HeicFile.Build(HeicFile.Exif(GpsTiff.Build(48), tooLong: 50)), HeicFile.Picture, 3, 60) },
            { "HEIC: more metadata items than any camera writes", HeicFile.Build([.. Enumerable.Repeat(HeicFile.Exif(GpsTiff.Build(48)), 17)]) },
            { "HEIC: no index", [.. HeicFile.Build(HeicFile.Exif(GpsTiff.Build(48))).AsSpan(0, 24), .. GpsTiff.Build(48), .. HeicFile.Picture] },
            { "HEIC: cut off in its index", HeicFile.Build(HeicFile.Exif(GpsTiff.Build(48)))[..60] },
            { "JPEG: a GPS value that runs into the picture", Jpeg(tooLong) },
            { "JPEG: a GPS value over the focal length", Jpeg(GpsTiff.Build(48, fractions: 4)) },
        };
    }

    [Fact]
    public void AJpegsSecondExifSegment_GoesWhole_EvenADamagedOne()
    {
        var photo = Jpeg(GpsTiff.Build(48), [.. "IX*\0"u8, .. GpsTiff.Build(49).AsSpan(4)]);

        Assert.Equal(PhotoPlaceResult.Erased, PhotoPlaceEraser.Erase(photo));

        Assert.False(Has(photo, GpsTiff.Latitude(48)) || Has(photo, GpsTiff.Latitude(49)));
        Assert.True(Has(photo, GpsTiff.FocalLength));
        Assert.True(photo.AsSpan().EndsWith(JpegPicture));
    }

    /// <summary>Changes one byte of an item's entry in the index: a 4-byte place, then a 4-byte length.</summary>
    private static byte[] ChangeIndex(byte[] photo, byte[] item, int at, int by)
    {
        var start = photo.AsSpan().LastIndexOf(item);
        var entry = photo.AsSpan().IndexOf(new byte[] { 0, 0, (byte)(start >> 8), (byte)start });
        photo[entry + at] = (byte)(photo[entry + at] + by);
        return photo;
    }

    /// <summary>The item list names one item fewer: the last one, the picture.</summary>
    private static byte[] OneItemLess(byte[] photo)
    {
        photo[photo.AsSpan().IndexOf("iinf"u8) + 9]--;
        return photo;
    }

    private static byte[] Jpeg(params byte[][] tiffs)
    {
        List<byte> photo = [0xFF, 0xD8];
        foreach (var tiff in tiffs)
        {
            var length = tiff.Length + 8;
            photo.AddRange([0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. "Exif\0\0"u8, .. tiff]);
        }

        return [.. photo, .. JpegPicture];
    }

    private static byte[] Text(string text) => System.Text.Encoding.UTF8.GetBytes(text);

    private static bool Has(byte[] file, byte[] what) => file.AsSpan().IndexOf(what) >= 0;
}
