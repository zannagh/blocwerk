// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// A hold the editor changed: its whole new state, as the web editor sends it (<see cref="HoldEdit.FromEditorState"/>).
/// Colour, category, kickboard, material and hand type are written as sent (null clears); the outline and the name are
/// kept when left out.
/// </summary>
public sealed class DevicePanelHoldUpdate
{
    /// <summary>The hold.</summary>
    public Guid Id { get; set; }

    /// <summary>Centre across the panel photo, 0..1.</summary>
    public double X { get; set; }

    /// <summary>Centre down the panel photo, 0..1.</summary>
    public double Y { get; set; }

    /// <summary>Radius in photo widths.</summary>
    public double Radius { get; set; }

    /// <summary>The colour; null clears it.</summary>
    public string? Color { get; set; }

    /// <summary>True when the colour is only sent back unchanged and is still the detection's proposal.</summary>
    public bool ColorStillProposed { get; set; }

    /// <summary>Hand or Foot.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<HoldCategory>))]
    public HoldCategory Category { get; set; }

    /// <summary>True for a hold on the kickboard.</summary>
    public bool IsOnKickboard { get; set; }

    /// <summary>The outline (offsets from the centre); left out, it is kept (see <see cref="ResetToCircle"/>).</summary>
    public List<ShapePoint>? ShapePoints { get; set; }

    /// <summary>For a smooth outline, the points the user placed.</summary>
    public List<ShapePoint>? ShapeControlPoints { get; set; }

    /// <summary>True to drop the outline and make the hold a circle again.</summary>
    public bool ResetToCircle { get; set; }

    /// <summary>The name; left out, it is kept.</summary>
    public string? Name { get; set; }

    /// <summary>The material; null clears it.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<HoldMaterial>))]
    public HoldMaterial? Material { get; set; }

    /// <summary>The hand type; null clears it.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<HoldHandType>))]
    public HoldHandType? HandType { get; set; }

    /// <summary>The hold this one is screwed onto (a saved id, or an added hold's clientId); left out, it is kept.</summary>
    public Guid? StackedOnHoldId { get; set; }

    /// <summary>True to take the hold off the one it is stacked on.</summary>
    public bool Unstack { get; set; }

    /// <summary>The service's edit for this state; <paramref name="saved"/> maps added holds' client ids to their saved ids.</summary>
    public HoldEdit ToEdit(IReadOnlyDictionary<Guid, Guid> saved) =>
        HoldEdit.FromEditorState(
            X, Y, Radius, Color, Category, IsOnKickboard, ShapePoints, Name, Material, HandType,
            flagBouldersOnMove: false,
            colorStillProposed: ColorStillProposed,
            resetToCircle: ResetToCircle,
            shapeControlPoints: ShapeControlPoints,
            stackedOn: Unstack ? FieldUpdate<Guid?>.Set(null)
                : StackedOnHoldId is { } on ? FieldUpdate<Guid?>.Set(saved.TryGetValue(on, out var id) ? id : on)
                : FieldUpdate<Guid?>.Keep);
}
