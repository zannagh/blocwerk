// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared.Toolbar;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The wall editor's toolbar: which tools and switches there are, and when each is offered.</summary>
public partial class WallPhotoEditor
{
    /// <summary>
    /// Where the toolbar sits. Resolved from the member's own cookie preference in
    /// <see cref="OnInitializedAsync"/> — deliberately NOT a parameter: every host would otherwise
    /// have to thread the same value through, and each of them would be one more place to forget it.
    /// </summary>
    private ToolbarPlacement placement = ToolbarPlacement.TopBar;

    /// <summary>
    /// The picked tool, owned by <see cref="UnifiedToolbar"/>. This component READS it (to decide
    /// what a tap on the photo means) and writes it only through <see cref="SetMode"/>, which is the
    /// same object the toolbar writes — there is no second copy.
    /// </summary>
    private readonly HoldTouchupSurface tools = new();

    private ToolbarSpec? toolbarSpec;

    // Built once: every gate is a live Func, so a cached spec still reflects the current state and a
    // drag does not re-allocate thirty records per frame.
    private ToolbarSpec Toolbar => toolbarSpec ??= BuildToolbarSpec();

    private ToolbarSpec BuildToolbarSpec() => new()
    {
        Status = StatusRow,
        IdleRow = RowIdle,
        Groups =
        [
            new ToolbarGroup { Id = "history", Items = [UndoItem, RedoItem] },
            new ToolbarGroup
            {
                Id = "view",
                Items =
                [
                    LayersItem,
                    new ToolbarItem
                    {
                        Id = "show-names", Kind = ToolbarItemKind.Toggle, Label = "Show hold names",
                        ShortcutKey = "L", Icon = IconName, Visible = () => !HasNewFace, IsOn = () => _showNames,
                        OnInvoke = EventCallback.Factory.Create(this, ToggleShowNames),
                    },
                    new ToolbarItem
                    {
                        Id = "show-incomplete", Kind = ToolbarItemKind.Toggle, Label = "Highlight incomplete holds",
                        Icon = IconIncomplete, Visible = () => CanEdit && !HasNewFace, IsOn = () => _showIncomplete,
                        OnInvoke = EventCallback.Factory.Create(this, ToggleIncompleteCriteria),
                    },
                    new ToolbarItem
                    {
                        Id = "show-suggested", Kind = ToolbarItemKind.Toggle, Label = "Show suggested-colour marks",
                        Icon = IconSuggested, Visible = () => CanEdit && SuggestedCount > 0 && !HasNewFace, IsOn = () => _showSuggested,
                        Badge = () => SuggestedBadge,
                        OnInvoke = EventCallback.Factory.Create(this, ToggleShowSuggested),
                    },
                    new ToolbarItem
                    {
                        Id = "show-border", Kind = ToolbarItemKind.Toggle, Label = "Show wall border",
                        ShortcutKey = "O", Icon = IconEye, Visible = () => BorderToggleAvailable && !HasNewFace,
                        IsOn = () => _showBorder,
                        OnInvoke = EventCallback.Factory.Create(this, ToggleShowBorder),
                    },
                    new ToolbarItem
                    {
                        Id = "show-changes", Kind = ToolbarItemKind.Toggle, Label = "Highlight holds marked changed",
                        Icon = IconChanges, Visible = () => CanEdit && ChangeReview && !HasNewFace,
                        IsOn = () => _showChanges, Badge = () => ChangedBadge,
                        OnInvoke = EventCallback.Factory.Create(this, ToggleShowChanges),
                    },
                    new ToolbarItem
                    {
                        Id = "sharp-picture", Kind = ToolbarItemKind.Toggle, Label = "Sharp picture",
                        Icon = IconSharpPicture, Visible = () => HasSharpPicture && !HasNewFace, IsOn = () => sharpPicture,
                        OnInvoke = EventCallback.Factory.Create(this, ToggleSharpPicture),
                    },
                    new ToolbarItem
                    {
                        Id = "usage", Kind = ToolbarItemKind.Toggle, Label = "Show which holds a boulder uses",
                        ShortcutKey = "U", Icon = IconUsage, Visible = () => OnRequestHoldUsage != null && !HasNewFace,
                        IsOn = () => _showUsage, Row = RowUsage,
                        OnInvoke = EventCallback.Factory.Create(this, ToggleUsageMode),
                    },
                ],
            },
            new ToolbarGroup
            {
                Id = "holds",
                Items =
                [
                    new ToolbarItem { Id = "add", Kind = ToolbarItemKind.Tool, Tool = HoldTouchupTool.Add, Label = "Add hold", ShortcutKey = "A", Icon = IconAdd, Visible = () => HoldToolsAvailable, Row = RowAdd },
                    new ToolbarItem { Id = "move", Kind = ToolbarItemKind.Tool, Tool = HoldTouchupTool.Move, Label = "Select / Move", ShortcutKey = "M", Icon = IconMove, Visible = () => HoldToolsAvailable, Row = RowMove },
                    new ToolbarItem { Id = "shape", Kind = ToolbarItemKind.Tool, Tool = HoldTouchupTool.Shape, Label = "Edit hold shape", ShortcutKey = "S", Icon = IconShape, Visible = () => HoldToolsAvailable, Row = RowShape },
                    new ToolbarItem { Id = "paint", Kind = ToolbarItemKind.Tool, Tool = HoldTouchupTool.Paint, Label = "Paint colour", ShortcutKey = "P", Icon = IconPaint, Visible = () => HoldToolsAvailable, Row = RowPaint, ActiveStyle = () => $"background: {GetCssColor(_paintColor)};" },
                    new ToolbarItem { Id = "pipette", Kind = ToolbarItemKind.Tool, Tool = HoldTouchupTool.Pipette, Label = "Pipette — copy properties between holds", ShortcutKey = "E", Icon = IconPipette, Visible = () => HoldToolsAvailable, Row = RowPipette },
                    new ToolbarItem { Id = "name", Kind = ToolbarItemKind.Tool, Tool = HoldTouchupTool.Name, Label = "Name hold", ShortcutKey = "N", Icon = IconName, Visible = () => HoldToolsAvailable, Row = RowName },
                    new ToolbarItem { Id = "delete", Kind = ToolbarItemKind.Tool, Tool = HoldTouchupTool.Delete, Label = "Delete hold", ShortcutKey = "D", Icon = IconDelete, Visible = () => HoldToolsAvailable, Danger = true, Row = RowDelete },
                    new ToolbarItem { Id = "shape-tilt", Kind = ToolbarItemKind.Tool, Tool = HoldTouchupTool.ShapeTilt, Label = "Tilt hold shape", ShortcutKey = "T", Icon = IconTilt, Visible = () => HoldToolsAvailable, Row = RowShapeTilt },
                    PullItem,
                ],
            },
            new ToolbarGroup
            {
                Id = "wall",
                Items =
                [
                    new ToolbarItem { Id = "border", Kind = ToolbarItemKind.Tool, Tool = HoldTouchupTool.Border, Label = "Edit wall border", ShortcutKey = "B", Icon = IconBorder, Visible = () => BorderToolAvailable, Row = RowBorder },
                ],
            },
            new ToolbarGroup
            {
                Id = "lifecycle",
                Items =
                [
                    new ToolbarItem { Id = "make-actual", Kind = ToolbarItemKind.Tool, Tool = HoldTouchupTool.MakeActual, Label = "Make a virtual hold actual", ShortcutKey = "K", Icon = IconMakeActual, Visible = () => WallHoldToolsAvailable, Row = RowMakeActual },
                    new ToolbarItem { Id = "join-virtual", Kind = ToolbarItemKind.Tool, Tool = HoldTouchupTool.JoinVirtual, Label = "Join duplicate virtual holds", ShortcutKey = "J", Icon = IconJoinVirtual, Visible = () => WallHoldToolsAvailable, Row = RowJoinVirtual },
                    new ToolbarItem { Id = "mark-unchanged", Kind = ToolbarItemKind.Tool, Tool = HoldTouchupTool.MarkUnchanged, Label = "Mark a hold unchanged", ShortcutKey = "C", Icon = IconMarkUnchanged, Visible = () => WallHoldToolsAvailable, Row = RowMarkUnchanged },
                    new ToolbarItem { Id = "mark-changed", Kind = ToolbarItemKind.Tool, Tool = HoldTouchupTool.MarkChanged, Label = "Mark a hold changed", ShortcutKey = "X", Icon = IconMarkChanged, Visible = () => WallHoldToolsAvailable, Row = RowMarkChanged },
                    MergeHoldsItem,
                    SplitHoldItem,
                ],
            },
            new ToolbarGroup
            {
                Id = "commands",
                Items =
                [
                    new ToolbarItem
                    {
                        Id = "redetect", Kind = ToolbarItemKind.Command, Label = "Re-detect holds on this panel",
                        ShortcutKey = "R", Icon = IconRedetect,
                        Visible = () => HoldToolsAvailable && OnRedetectRequested.HasDelegate,
                        Enabled = () => !_isDetecting,
                        OnInvoke = EventCallback.Factory.Create(this, OnRedetect),
                    },
                    new ToolbarItem
                    {
                        Id = "link-panels", Kind = ToolbarItemKind.Command, Label = "Link the same hold across panels",
                        Icon = IconLinkPanels,
                        Visible = () => HoldToolsAvailable && HasMultiplePanels && OnLinkPanels.HasDelegate,
                        OnInvoke = EventCallback.Factory.Create(this, () => OnLinkPanels.InvokeAsync()),
                    },
                ],
            },
        ],
    };

    // The border pair used to be copy-pasted: once in the CanEdit branch and once again in a
    // BorderOnly branch below it. One item with the union of both gates replaces both copies.
    private bool HoldToolsAvailable => CanEdit && !BorderOnly;

    private bool BorderToolAvailable => CanEditShape && (BorderOnly || CanEdit);

    /// <summary>Whether the toolbar shows a tool that changes the wall. The hints speak of editing only then, whoever is looking.</summary>
    private bool AnyToolAvailable => HoldToolsAvailable || BorderToolAvailable;

    private bool BorderToggleAvailable => (CanEdit && !BorderOnly && !HoldsOnly) || (BorderOnly && CanEditShape);

    private string? ChangedBadge
    {
        get
        {
            var count = ReviewChangedCount;
            return count > 0 ? count.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
        }
    }

    /// <summary>The toolbar picked a tool; drop the previous tool's working state. See <see cref="SetMode"/>.</summary>
    private void OnToolPicked(HoldTouchupTool tool) => ClearToolState(tool);
}
