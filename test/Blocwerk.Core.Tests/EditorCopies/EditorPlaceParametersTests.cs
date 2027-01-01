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
        var editors = Editors("Pages/Walls/WallPage/WallPhotoStage.razor", "WallPhotoEditor");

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
            "WallId=Wall.Id", "Page=PanelEditorPage", "ResetToken=EditingPanel?.Id", "PhotoUrlOverride=@EditingPanelPhotoUrl", "ScanPanelId=EditingPanel?.Id", "ScanPhotoSha=@EditingPanel?.PhotoSha","Holds=EditingPanelHolds",
            "ShowKeptHolds=ShowKeptHolds", "BorderPoints=new List<ShapePoint>()", "CanEdit=true", "BottomToolbar=true",
            "ChangeReview=true", "CarriedHoldIds=CarriedHoldIds", "HoldMoves=HoldMoves", "OnBatchSave=OnPanelBatchSave", "OnUnsavedChanged=OnUnsavedHolds",
            "OnRedetectRequested=OnRedetectPanel", "OnMarkHoldModified=OnMarkHoldModified", "OnMakeHoldActual=OnMakeHoldActual",
            "OnMergeVirtualHold=OnMergeVirtualHold", "OnJoinVirtualHolds=OnJoinVirtualHolds", "OnHoldsRestructured=OnHoldsRestructured",
            "OnRestoreUnchangedHold=OnRestoreUnchangedHold", "HasMultiplePanels=LivePanels.Count >= 2", "OnLinkPanels=OnLinkPanels",
            "OnRequestHoldUsage=OnRequestHoldUsage");
        AssertGiven(
            editors[1],
            "WallId=Wall.Id", "Page=SinglePhotoEditorPage", "Holds=Holds", "PhotoUrlOverride=@GuestPhoto", "ShowKeptHolds=ShowKeptHolds", "BorderPoints=BorderPoints",
            "CanEdit=CanEditHolds && IsEditing", "CanEditShape=IsAdmin", "BottomToolbar=IsEditing", "ShareToken=@ShareToken",
            "OnBatchSave=OnBatchSave", "OnUnsavedChanged=OnUnsavedHolds", "OnBorderChanged=OnBorderChanged",
            "OnMarkHoldModified=OnMarkHoldModified", "OnMakeHoldActual=OnMakeHoldActual", "OnMergeVirtualHold=OnMergeVirtualHold",
            "OnJoinVirtualHolds=OnJoinVirtualHolds", "OnHoldsRestructured=OnHoldsRestructured", "OnRestoreUnchangedHold=OnRestoreUnchangedHold",
            "OnRequestHoldUsage=OnRequestHoldUsage");

        // What the page gives the stage for them.
        var stage = Given(Regex.Match(
            File.ReadAllText(Path.Combine(FeedBulkSiteScanner.RepoRoot(), "src/Blocwerk.Web/Components/Pages/Walls/WallDetail.razor")),
            "<WallPhotoStage(?<given>.*?)>\\s*<PanelTools>", RegexOptions.Singleline).Groups["given"].Value);
        Assert.Superset(
            new HashSet<string>
            {
                "Wall=_wall", "EditingPanel=_editingPanel", "EditingPanelHolds=_editingPanelHolds", "EditingPanelPhotoUrl=@EditingPanelPhotoUrl",
                "ShowKeptHolds=_showKeptHolds", "CarriedHoldIds=_editingPanelCarriedHoldIds", "HoldMoves=editingPanelMoves", "PanelEditorPage=PanelEditorPage",
                "SinglePhotoEditorPage=SinglePhotoEditorPage", "LivePanels=_livePanels", "Holds=_holds", "GuestPhoto=@GuestPhoto", "BorderPoints=_borderPoints",
                "CanEditHolds=_canEditHolds", "IsEditing=_isEditing", "IsAdmin=_isAdmin", "ShareToken=@ShareToken", "OnPanelBatchSave=OnPanelBatchSave",
                "OnBatchSave=OnBatchSave", "OnUnsavedHolds=OnUnsavedHolds", "OnRedetectPanel=OnRedetectPanel", "OnBorderChanged=OnBorderChanged",
                "OnMarkHoldModified=OnMarkHoldModified", "OnMakeHoldActual=OnMakeHoldActual", "OnMergeVirtualHold=OnMergeVirtualHold",
                "OnJoinVirtualHolds=OnJoinVirtualHolds", "OnHoldsRestructured=OnHoldsRestructured", "OnRestoreUnchangedHold=OnRestoreUnchangedHold",
                "OnLinkPanels=OpenLinkTool", "OnRequestHoldUsage=@(_isAnonymous ? null : LoadHoldUsage)",
            },
            stage);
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
