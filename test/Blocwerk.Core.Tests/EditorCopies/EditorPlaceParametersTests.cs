// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// <c>WallDetail</c> opens the editor in three places which the copies repeat by hand (<see cref="EditorPlaces"/>). What it
/// passes is written here in full, so nobody adds, drops or changes a parameter without looking at the copies.
/// </summary>
public sealed class EditorPlaceParametersTests
{
    [Fact]
    public void WallDetail_StillPassesWhatTheCopiesRepeat()
    {
        var page = File.ReadAllText(Path.Combine(FeedBulkSiteScanner.RepoRoot(), "src/Blocwerk.Web/Components/Pages/Walls/WallDetail.razor"));
        var editors = Regex.Matches(page, "<WallPhotoEditor(?<given>.*?)/>", RegexOptions.Singleline).Select(m => Given(m.Groups["given"].Value)).ToList();

        Assert.Equal(3, editors.Count);
        AssertGiven(
            editors[0],
            "WallId=_wall.Id", "Holds=_holds", "BorderPoints=_borderPoints", "CanEdit=false", "CanEditShape=_isAdmin", "BorderOnly=true",
            "OnBorderChanged=OnBorderChanged");
        AssertGiven(
            editors[1],
            "WallId=_wall.Id", "Page=PanelEditorPage", "ResetToken=_editingPanel?.Id", "PhotoUrlOverride=@EditingPanelPhotoUrl", "Holds=_editingPanelHolds",
            "ShowKeptHolds=_showKeptHolds", "BorderPoints=new List<ShapePoint>()", "CanEdit=true", "BottomToolbar=true",
            "ChangeReview=true", "CarriedHoldIds=_editingPanelCarriedHoldIds", "HoldMoves=editingPanelMoves", "OnBatchSave=OnPanelBatchSave", "OnUnsavedChanged=OnUnsavedHolds",
            "OnRedetectRequested=OnRedetectPanel", "OnMarkHoldModified=OnMarkHoldModified", "OnMakeHoldActual=OnMakeHoldActual",
            "OnMergeVirtualHold=OnMergeVirtualHold", "OnJoinVirtualHolds=OnJoinVirtualHolds", "OnHoldsRestructured=OnHoldsRestructured",
            "OnRestoreUnchangedHold=OnRestoreUnchangedHold", "HasMultiplePanels=_livePanels.Count >= 2", "OnLinkPanels=OpenLinkTool",
            "OnRequestHoldUsage=@(_isAnonymous ? null : LoadHoldUsage)");
        AssertGiven(
            editors[2],
            "WallId=_wall.Id", "Page=SinglePhotoEditorPage", "Holds=_holds", "PhotoUrlOverride=@GuestPhoto", "ShowKeptHolds=_showKeptHolds", "BorderPoints=_borderPoints",
            "CanEdit=_canEditHolds && _isEditing", "CanEditShape=_isAdmin", "BottomToolbar=_isEditing", "ShareToken=@ShareToken",
            "OnBatchSave=OnBatchSave", "OnUnsavedChanged=OnUnsavedHolds", "OnBorderChanged=OnBorderChanged",
            "OnMarkHoldModified=OnMarkHoldModified", "OnMakeHoldActual=OnMakeHoldActual", "OnMergeVirtualHold=OnMergeVirtualHold",
            "OnJoinVirtualHolds=OnJoinVirtualHolds", "OnHoldsRestructured=OnHoldsRestructured", "OnRestoreUnchangedHold=OnRestoreUnchangedHold",
            "OnRequestHoldUsage=@(_isAnonymous ? null : LoadHoldUsage)");
    }

    private static HashSet<string> Given(string attributes) =>
        [.. Regex.Matches(attributes, "(?<![@\\w])(?<name>\\w+)=\"(?<value>[^\"]*)\"").Select(m => $"{m.Groups["name"].Value}={m.Groups["value"].Value}")];

    private static void AssertGiven(HashSet<string> given, params string[] expected) => Assert.Equal(expected.Order(StringComparer.Ordinal), given.Order(StringComparer.Ordinal));
}
