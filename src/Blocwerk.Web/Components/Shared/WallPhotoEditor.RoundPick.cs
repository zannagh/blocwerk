// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The outline a round hold is offered while the Shape or Tilt tool has it, so there is something to drag. It is drawn and
/// handed to the tools, never written on the hold: only a drag, a tilt or a stroke gives the hold an outline.
/// </summary>
public partial class WallPhotoEditor
{
    private Guid? ShapeEditHoldId { get; set; }

    private List<ShapePoint>? DrawnOutline(Hold hold) =>
        hold.ShapePoints ?? (IsPickedToShape(hold) ? ShapePoint.DefaultOctagon(hold.Radius) : null);

    private bool IsPickedToShape(Hold hold) =>
        (_mode == HoldTouchupTool.Shape && hold.Id == ShapeEditHoldId)
        || (_mode == HoldTouchupTool.ShapeTilt && hold.Id == _shapeTiltHoldId);
}
