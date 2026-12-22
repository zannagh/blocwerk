// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using System.Text;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Scan;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>A scan's photo loses the names of people in its EXIF; the camera's and the lens's stay.</summary>
public class PhotoNameEraserTests
{
    private const ushort Artist = 0x013B;
    private const ushort Copyright = 0x8298;
    private const ushort XpAuthor = 0x9C9D;
    private const ushort CameraOwner = 0xA430;
    private const ushort Make = 0x010F;
    private const ushort LensModel = 0xA434;

    private static readonly byte[] Ftyp = [0, 0, 0, 0x18, .. "ftypheic"u8, 0, 0, 0, 0, .. "mif1heic"u8];

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void EveryNameGoes_AndCameraAndLensStay(bool little, bool jpeg)
    {
        var photo = Photo(new ExifTextBlock(little).Build(
            first: [(Make, "Maker"), (Artist, "Alice Artist"), (Copyright, "Carol Copyright"), (XpAuthor, "Xaver Author")],
            exif: [(CameraOwner, "Olga Owner"), (LensModel, "Lens 24mm")],
            thumbnail: [(Artist, "Tom Thumb")]), jpeg);
        var size = photo.Length;

        Assert.Equal(PhotoPlaceResult.Erased, PhotoPlaceEraser.Erase(photo));

        Assert.Equal(size, photo.Length);
        Assert.All(new[] { "Alice", "Carol", "Xaver", "Olga", "Tom" }, name => Assert.False(Has(photo, name)));
        Assert.True(Has(photo, "Maker") && Has(photo, "Lens 24mm"));
        Assert.Equal(PhotoPlaceResult.Clean, PhotoPlaceEraser.Erase(photo));
    }

    [Fact]
    public void AShortName_StandsInItsEntry_AndGoesToo()
    {
        var photo = Photo(new ExifTextBlock(little: true).Build(first: [(Artist, "Bo")], exif: [], thumbnail: []), jpeg: false);

        Assert.Equal(PhotoPlaceResult.Erased, PhotoPlaceEraser.Erase(photo));

        Assert.False(Has(photo, "Bo"));
    }

    [Fact]
    public void ANameThatDoesNotFit_IsNeverCalledClean()
    {
        var tiff = new ExifTextBlock(little: true).Build(first: [(Artist, "Alice Artist")], exif: [], thumbnail: []);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(14), 90000); // The first entry's count.

        Assert.Equal(PhotoPlaceResult.Unreadable, PhotoPlaceEraser.Erase(Photo(tiff, jpeg: false)));
    }

    private static byte[] Photo(byte[] tiff, bool jpeg)
    {
        if (!jpeg)
        {
            return [.. Ftyp, .. tiff, 9, 9];
        }

        var length = tiff.Length + 8;
        return
        [
            0xFF, 0xD8, 0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. "Exif\0\0"u8, .. tiff,
            0xFF, 0xDA, 0x00, 0x02, 0x11, 0x22, 0x33, 0xFF, 0xD9,
        ];
    }

    private static bool Has(byte[] file, string text) => file.AsSpan().IndexOf(Encoding.ASCII.GetBytes(text)) >= 0;
}
