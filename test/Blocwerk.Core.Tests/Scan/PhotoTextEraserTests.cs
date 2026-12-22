// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using System.Text;
using Blocwerk.Core.Capture.Scan;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>
/// Names outside of EXIF and XMP: a colour profile called after its owner, and a HEIC's data items, item names, descriptions
/// and boxes that are not the picture's. The picture and its colours stay.
/// </summary>
public class PhotoTextEraserTests
{
    [Fact]
    public void AJpegsColourProfile_LosesItsTexts_AndKeepsItsColours()
    {
        var photo = Jpeg(IccProfile.Build(), 1);

        AssertErased(photo);

        Assert.True(Has(photo, IccProfile.Colours) && Has(photo, IccProfile.Unknown));
    }

    [Fact]
    public void AProfileInPieces_ChangesInTheSameBytesAsAWholeOne()
    {
        var whole = Jpeg(IccProfile.Build(), 1);
        var split = Jpeg(IccProfile.Build(), 3);

        Assert.Equal(PhotoPlaceResult.Erased, PhotoPlaceEraser.Erase(whole));
        Assert.Equal(PhotoPlaceResult.Erased, PhotoPlaceEraser.Erase(split));

        Assert.Equal(Profile(whole, 1), Profile(split, 3));
    }

    [Theory]
    [InlineData("a piece is missing")]
    [InlineData("a text reaches into the colours")]
    [InlineData("it says it is longer")]
    [InlineData("it is no profile")]
    public void AProfileThatDoesNotFit_IsUnreadable_AndNothingIsWritten(string how)
    {
        var profile = IccProfile.Build();
        switch (how)
        {
            case "a text reaches into the colours":
                profile[132 + 11] += 4;
                break;
            case "it says it is longer":
                profile[3]++;
                break;
            case "it is no profile":
                profile[36] = 0;
                break;
        }

        var photo = Jpeg(profile, 3);
        if (how == "a piece is missing")
        {
            photo[photo.AsSpan().IndexOf("ICC_PROFILE\0"u8) + 12] = 2; // The first piece says it is the second.
        }

        var before = photo.ToArray();

        Assert.Equal(PhotoPlaceResult.Unreadable, PhotoPlaceEraser.Erase(photo));
        Assert.Equal(before, photo);
    }

    [Fact]
    public void AHeicsOtherTexts_AllGo_AndItsPictureStays()
    {
        var photo = HeicTextFile.Build();

        AssertErased(photo);

        Assert.True(Has(photo, IccProfile.Colours) && Has(photo, IccProfile.Unknown));
        Assert.True(Has(photo, "hvcC settings"u8) && photo.AsSpan().EndsWith(HeicFile.Picture));
        Assert.False(Has(photo, "uuid"u8) || Has(photo, "mpvd"u8));
    }

    [Fact]
    public void AHeicWithSomethingBehindItsLastBox_IsUnreadable()
    {
        byte[] photo = [.. HeicTextFile.Build(), .. "Alice was here, and this is no box"u8];
        var before = photo.ToArray();

        Assert.Equal(PhotoPlaceResult.Unreadable, PhotoPlaceEraser.Erase(photo));
        Assert.Equal(before, photo);
    }

    [Fact]
    public void AHeicWithASecondIndex_IsUnreadable()
    {
        byte[] photo = [.. HeicTextFile.Build(), .. HeicFile.Box("meta", [0, 0, 0, 0, .. HeicFile.Box("udta", "Alice"u8.ToArray())])];
        var before = photo.ToArray();

        Assert.Equal(PhotoPlaceResult.Unreadable, PhotoPlaceEraser.Erase(photo));
        Assert.Equal(before, photo);
    }

    [Theory]
    [InlineData("mdat")] // The picture's own box under another name.
    [InlineData("iprp")]
    public void ABoxWithAWrongType_NeverCostsThePicture(string type)
    {
        var photo = HeicTextFile.Build();
        photo[photo.AsSpan().IndexOf(Encoding.ASCII.GetBytes(type))]++;

        PhotoPlaceEraser.Erase(photo);

        Assert.True(Has(photo, "hvcC settings"u8) && photo.AsSpan().EndsWith(HeicFile.Picture));
    }

    [Fact]
    public void ADataItemThatReachesIntoThePicture_IsUnreadable()
    {
        var photo = HeicFile.Build((HeicFile.NamedData, "Alice"u8.ToArray(), 3));
        var before = photo.ToArray();

        Assert.Equal(PhotoPlaceResult.Unreadable, PhotoPlaceEraser.Erase(photo));
        Assert.Equal(before, photo);
    }

    [Fact]
    public void TooManyDataItems_AreUnreadable()
    {
        var items = Enumerable.Repeat((HeicFile.NamedData, "Alice"u8.ToArray(), 0), 17).ToArray();

        Assert.Equal(PhotoPlaceResult.Erased, PhotoPlaceEraser.Erase(HeicFile.Build(items[1..])));
        Assert.Equal(PhotoPlaceResult.Unreadable, PhotoPlaceEraser.Erase(HeicFile.Build(items)));
    }

    private static void AssertErased(byte[] photo)
    {
        var size = photo.Length;

        Assert.Equal(PhotoPlaceResult.Erased, PhotoPlaceEraser.Erase(photo));

        Assert.Equal(size, photo.Length);
        Assert.False(Has(photo, "Alice"u8) || Has(photo, Encoding.BigEndianUnicode.GetBytes("Alice")) || Has(photo, "4711"u8));
        Assert.False(Has(photo, [0xEE, 0xEE, 0xEE, 0xEE])); // The profile's checksum.
        Assert.Equal(PhotoPlaceResult.Clean, PhotoPlaceEraser.Erase(photo));
    }

    private static byte[] Jpeg(byte[] profile, int pieces)
    {
        List<byte> photo = [0xFF, 0xD8];
        foreach (var (index, piece) in profile.Chunk((profile.Length + pieces - 1) / pieces).Index())
        {
            var length = new byte[2];
            BinaryPrimitives.WriteUInt16BigEndian(length, (ushort)(piece.Length + 16));
            photo.AddRange([0xFF, 0xE2, .. length, .. "ICC_PROFILE\0"u8, (byte)(index + 1), (byte)pieces, .. piece]);
        }

        return [.. photo, 0xFF, 0xDA, 0x00, 0x02, 0x11, 0x22, 0x33, 0xFF, 0xD9];
    }

    private static byte[] Profile(byte[] photo, int pieces)
    {
        List<byte> profile = [];
        var at = 2;
        for (var i = 0; i < pieces; i++)
        {
            var end = at + 2 + BinaryPrimitives.ReadUInt16BigEndian(photo.AsSpan(at + 2));
            profile.AddRange(photo[(at + 18)..end]);
            at = end;
        }

        return [.. profile];
    }

    private static bool Has(byte[] file, ReadOnlySpan<byte> what) => file.AsSpan().IndexOf(what) >= 0;
}
