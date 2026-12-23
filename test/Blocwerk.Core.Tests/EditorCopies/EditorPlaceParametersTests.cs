// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// <c>WallDetail</c> opens the editor in three places which the copies repeat by hand (<see cref="EditorPlaces"/>). What it
/// passes today has to stay; more may be added.
/// </summary>
public sealed class EditorPlaceParametersTests
{
    [Fact]
    public void WallDetail_StillPassesWhatTheCopiesRepeat()
    {
        var page = File.ReadAllText(Path.Combine(FeedBulkSiteScanner.RepoRoot(), "src/Blocwerk.Web/Components/Pages/Walls/WallDetail.razor"));
        var editors = Regex.Matches(page, "<WallPhotoEditor(?<given>.*?)/>", RegexOptions.Singleline).Select(m => Given(m.Groups["given"].Value)).ToList();

        Assert.Equal(3, editors.Count);
        AssertGiven(editors[0], "BorderPoints=_borderPoints", "BorderOnly=true", "CanEdit=false", "CanEditShape=_isAdmin", "OnBorderChanged=OnBorderChanged");
        AssertGiven(
            editors[1], "CanEdit=true", "BottomToolbar=true", "IsStaging=false", "ManualAlignment=false", "ChangeReview=true", "ResetToken=_editingPanel?.Id",
            "CarriedHoldIds=_editingPanelCarriedHoldIds", "BorderPoints=new List<ShapePoint>()", "HasMultiplePanels=_livePanels.Count >= 2",
            "OnRedetectRequested=OnRedetectPanel", "OnLinkPanels=OpenLinkTool", "OnBatchSave=OnPanelBatchSave", "OnHoldsRestructured=OnHoldsRestructured");
        AssertGiven(
            editors[2], "CanEdit=_canEditHolds && _isEditing", "CanEditShape=_isAdmin", "BottomToolbar=_isEditing", "BorderPoints=_borderPoints",
            "LiveGeneration=_wall.CurrentGeneration", "OnBatchSave=OnBatchSave", "OnBorderChanged=OnBorderChanged", "OnHoldsRestructured=OnHoldsRestructured");
    }

    private static HashSet<string> Given(string attributes) =>
        [.. Regex.Matches(attributes, "(?<name>@?\\w+)=\"(?<value>[^\"]*)\"").Select(m => $"{m.Groups["name"].Value}={m.Groups["value"].Value}")];

    private static void AssertGiven(HashSet<string> given, params string[] expected) => Assert.Empty(expected.Except(given));
}
