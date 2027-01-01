// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// <c>WallDetail</c> opens the editor in three places which the copies repeat by hand (<see cref="EditorPlaces"/>), the one for
/// the border through <c>WallBorderSetting</c>. What they pass is written here in full, so nobody adds, drops or changes a parameter without looking at the copies.
/// </summary>
public sealed class EditorPlaceParametersTests
{
    [Fact]
    public void WallDetail_StillPassesWhatTheCopiesRepeat()
    {
        var border = Editors("Shared/WallBorderSetting.razor", "WallPhotoEditor");
        var editors = Editors("Pages/Walls/WallDetail.razor", "WallPhotoEditor");

        // Today's, and the one in the new editor's window.
        Assert.Equal(2, border.Count);
        Assert.Equal(2, editors.Count);
        // The border's place is on the Wall Shape card: what the card passes, and what the page gives the card for it.
        AssertGiven(
            Assert.Single(Editors("Pages/Walls/WallPage/WallShapeCard.razor", "WallBorderSetting")),
            "WallId=Wall.Id", "Holds=Holds", "BorderPoints=BorderPoints", "CanEditShape=IsAdmin",
            "OnBorderChanged=OnBorderChanged");
        Assert.Superset(
            new HashSet<string> { "Wall=_wall", "Holds=_holds", "BorderPoints=_borderPoints", "IsAdmin=_isAdmin", "OnBorderChanged=OnBorderChanged" },
            Assert.Single(Editors("Pages/Walls/WallDetail.razor", "WallShapeCard")));
        AssertGiven(
            border[0],
            "WallId=WallId", "Holds=Holds", "BorderPoints=BorderPoints", "CanEdit=false", "CanEditShape=CanEditShape", "BorderOnly=true",
            "OnBorderChanged=OnBorderChanged");
        AssertGiven(
            editors[0],
            "WallId=_wall.Id", "Page=PanelEditorPage", "ResetToken=_editingPanel?.Id", "PhotoUrlOverride=@EditingPanelPhotoUrl", "ScanPanelId=_editingPanel?.Id", "ScanPhotoSha=@_editingPanel?.PhotoSha","Holds=_editingPanelHolds",
            "ShowKeptHolds=_showKeptHolds", "BorderPoints=new List<ShapePoint>()", "CanEdit=true", "BottomToolbar=true",
            "ChangeReview=true", "CarriedHoldIds=_editingPanelCarriedHoldIds", "HoldMoves=editingPanelMoves", "OnBatchSave=OnPanelBatchSave", "OnUnsavedChanged=OnUnsavedHolds",
            "OnRedetectRequested=OnRedetectPanel", "OnMarkHoldModified=OnMarkHoldModified", "OnMakeHoldActual=OnMakeHoldActual",
            "OnMergeVirtualHold=OnMergeVirtualHold", "OnJoinVirtualHolds=OnJoinVirtualHolds", "OnHoldsRestructured=OnHoldsRestructured",
            "OnRestoreUnchangedHold=OnRestoreUnchangedHold", "HasMultiplePanels=_livePanels.Count >= 2", "OnLinkPanels=OpenLinkTool",
            "OnRequestHoldUsage=@(_isAnonymous ? null : LoadHoldUsage)");
        AssertGiven(
            editors[1],
            "WallId=_wall.Id", "Page=SinglePhotoEditorPage", "Holds=_holds", "PhotoUrlOverride=@GuestPhoto", "ShowKeptHolds=_showKeptHolds", "BorderPoints=_borderPoints",
            "CanEdit=_canEditHolds && _isEditing", "CanEditShape=_isAdmin", "BottomToolbar=_isEditing", "ShareToken=@ShareToken",
            "OnBatchSave=OnBatchSave", "OnUnsavedChanged=OnUnsavedHolds", "OnBorderChanged=OnBorderChanged",
            "OnMarkHoldModified=OnMarkHoldModified", "OnMakeHoldActual=OnMakeHoldActual", "OnMergeVirtualHold=OnMergeVirtualHold",
            "OnJoinVirtualHolds=OnJoinVirtualHolds", "OnHoldsRestructured=OnHoldsRestructured", "OnRestoreUnchangedHold=OnRestoreUnchangedHold",
            "OnRequestHoldUsage=@(_isAnonymous ? null : LoadHoldUsage)");
    }

    private static List<HashSet<string>> Editors(string file, string component)
    {
        var page = File.ReadAllText(Path.Combine(FeedBulkSiteScanner.RepoRoot(), "src/Blocwerk.Web/Components", file));
        return [.. Regex.Matches(page, $"<{component}(?<given>.*?)/>", RegexOptions.Singleline).Select(m => Given(m.Groups["given"].Value))];
    }

    private static HashSet<string> Given(string attributes) =>
        [.. Regex.Matches(attributes, "(?<![@\\w])(?<name>\\w+)=\"(?<value>[^\"]*)\"").Select(m => $"{m.Groups["name"].Value}={m.Groups["value"].Value}")];

    private static void AssertGiven(HashSet<string> given, params string[] expected) => Assert.Equal(expected.Order(StringComparer.Ordinal), given.Order(StringComparer.Ordinal));
}
