// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;

namespace Blocwerk.Core.Tests;

/// <summary>The wall page saves an empty wall's first photo before the search for holds, and shows that search.</summary>
public class WallFirstPhotoPageSourceTests
{
    // The page's markup and every part of its code, so that a call is found wherever it stands.
    private readonly string page = string.Concat(Directory.GetFiles(Path.GetDirectoryName(PagePath())!, "WallDetail*")
        .Where(f => f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal))
        .Order(StringComparer.Ordinal)
        .Select(File.ReadAllText));

    [Fact]
    public void ThePrompt_SavesThePhotoFirst()
    {
        Assert.Contains("WallService.UploadFirstPhotoAsync(WallId, photo, type)", page);
        Assert.DoesNotContain("UploadPhotoAsync(", page);
        Assert.DoesNotContain("holds detected", page);
    }

    [Fact]
    public void TheSearchLine_IsMadeAnew_WhenASearchBecomesDue() =>
        Assert.Contains("<InitialPhotoStatus @key=\"@((WallId, \"photo\", PhotoSearchDue))\"", page);

    [Fact]
    public void AnotherWall_ForgetsThatThisOnesSearchWasWatched() =>
        Assert.Matches(@"_loadedWallId == WallId[\s\S]{0,1200}searchWatched = null;[\s\S]{0,600}LoadWallAndListFiltersAsync\(restored: false\)", File.ReadAllText(ReloadPath()));

    private static string PagePath([CallerFilePath] string thisFile = "") => Path.GetFullPath(Path.Combine(
        Path.GetDirectoryName(thisFile)!, "..", "..", "src", "Blocwerk.Web", "Components", "Pages", "Walls", "WallDetail.razor"));

    // Where the page goes to another wall is in a part of its own.
    private static string ReloadPath() => PagePath().Replace("WallDetail.razor", "WallDetail.Reload.cs", StringComparison.Ordinal);
}
