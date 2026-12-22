// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Demo;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>What a look-over save may say, without a database.</summary>
public sealed class DemoLookOverRulesTests
{
    private static readonly DemoLookOverItem[] Items =
    [
        new(DemoLookOverKind.WallName, "Attic", null, DemoPhotoChoice.Keep, null, null),
        new(DemoLookOverKind.SegmentName, "Anna's slab", null, DemoPhotoChoice.Keep, null, null),
        new(DemoLookOverKind.WallPhoto, "ab", null, DemoPhotoChoice.Keep, "Wall photo", null),
        new(DemoLookOverKind.PanelPhoto, "cd", null, DemoPhotoChoice.Keep, "Panel 1, 1", Guid.NewGuid(), "ef"),
    ];

    [Fact]
    public void TheWallsOwnPhoto_HasNoEarlierOne()
    {
        var error = Assert.Throws<UserFacingException>(() => Check(Edit(DemoLookOverKind.WallPhoto, "ab", null, DemoPhotoChoice.EarlierPhoto)));

        Assert.Contains("no earlier", error.Message);
        Check(Edit(DemoLookOverKind.WallPhoto, "ab", null, DemoPhotoChoice.LeaveOut));
        Check(Edit(DemoLookOverKind.PanelPhoto, "cd", null, DemoPhotoChoice.EarlierPhoto));
    }

    [Fact]
    public void APhotoTakesNoNewName_AndANameNoPhotoChoice()
    {
        Assert.Throws<UserFacingException>(() => Check(Edit(DemoLookOverKind.PanelPhoto, "cd", "Name", DemoPhotoChoice.Keep)));
        Assert.Throws<UserFacingException>(() => Check(Edit(DemoLookOverKind.SegmentName, "Anna's slab", "Slab", DemoPhotoChoice.LeaveOut)));
        Assert.Throws<UserFacingException>(() => Check(Edit(DemoLookOverKind.PanelPhoto, "cd", null, (DemoPhotoChoice)99)));
    }

    [Fact]
    public void ANewName_MustFitItsColumn()
    {
        var wall = DemoLookOverRules.MaxLength(DemoLookOverKind.WallName);

        Check(Edit(DemoLookOverKind.WallName, "Attic", new string('x', wall), DemoPhotoChoice.Keep));
        Assert.Throws<UserFacingException>(() => Check(Edit(DemoLookOverKind.WallName, "Attic", new string('x', wall + 1), DemoPhotoChoice.Keep)));
        Assert.Throws<UserFacingException>(() => Check(Edit(DemoLookOverKind.SegmentName, "Anna's slab", new string('x', 65), DemoPhotoChoice.Keep)));
        Assert.True(wall < 256);
    }

    [Fact]
    public void SomethingNotOnTheList_IsRefused()
    {
        var error = Assert.Throws<UserFacingException>(() => Check(Edit(DemoLookOverKind.SegmentName, "Gone", "X", DemoPhotoChoice.Keep)));

        Assert.Contains("load the list again", error.Message);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("  Slab ", "Slab")]
    public void ANewName_IsTrimmed_AndBlankMeansNone(string? typed, string? expected) =>
        Assert.Equal(expected, DemoLookOverRules.Clean(typed));

    private static DemoLookOverEdit Edit(DemoLookOverKind kind, string original, string? replacement, DemoPhotoChoice photo) =>
        new(kind, original, replacement, photo);

    private static void Check(DemoLookOverEdit edit) => DemoLookOverRules.Check(Items, [edit]);
}
