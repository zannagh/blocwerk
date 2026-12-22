// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using System.Text;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Scan;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>A scan's photo loses whatever can hold a person's name in its EXIF; the camera's and the lens's names stay.</summary>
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

    [Theory]
    [InlineData(0x010D)] // DocumentName
    [InlineData(0x010E)] // ImageDescription
    [InlineData(0x013C)] // HostComputer
    [InlineData(0x02BC)] // XMP
    [InlineData(0x83BB)] // IPTC
    [InlineData(0x8649)] // Photoshop
    [InlineData(0x9286)] // UserComment
    [InlineData(0x927C)] // MakerNote
    [InlineData(0x9C9B)] // XPTitle
    [InlineData(0x9C9C)] // XPComment
    [InlineData(0x9C9E)] // XPKeywords
    [InlineData(0x9C9F)] // XPSubject
    [InlineData(0xA436)] // ImageTitle
    [InlineData(0xA437)] // Photographer
    [InlineData(0xA438)] // ImageEditor
    public void FreeTextAndTheMakersBlock_GoFromEitherBlock(int tag)
    {
        var photo = Photo(new ExifTextBlock(little: false).Build(
            first: [(Make, "Maker"), ((ushort)tag, "By Alice")], exif: [((ushort)tag, "For Olga"), (LensModel, "Lens 24mm")], thumbnail: []), jpeg: true);

        Assert.Equal(PhotoPlaceResult.Erased, PhotoPlaceEraser.Erase(photo));

        Assert.False(Has(photo, "Alice") || Has(photo, "Olga"));
        Assert.True(Has(photo, "Maker") && Has(photo, "Lens 24mm"));
    }

    [Fact]
    public void AWrongLength_NeverReachesTheJpegsPicture()
    {
        var tiff = new ExifTextBlock(little: true).Build(first: [(Artist, "Alice Artist")], exif: [], thumbnail: []);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(14), 18); // More than the segment has left.
        var photo = Photo(tiff, jpeg: true);
        var picture = photo[^9..];

        Assert.Equal(PhotoPlaceResult.Unreadable, PhotoPlaceEraser.Erase(photo));

        Assert.Equal(picture, photo[^9..]);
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
