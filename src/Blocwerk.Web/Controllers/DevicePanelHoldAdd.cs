// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Web.Controllers;

/// <summary>A hold the editor added, on the panel photo.</summary>
public sealed class DevicePanelHoldAdd
{
    /// <summary>The caller's own id for the hold: the answer maps it to the saved id, and an update may name it as stackedOn.</summary>
    public Guid ClientId { get; set; }

    /// <summary>Centre across the panel photo, 0..1.</summary>
    public double X { get; set; }

    /// <summary>Centre down the panel photo, 0..1.</summary>
    public double Y { get; set; }

    /// <summary>Radius in photo widths.</summary>
    public double Radius { get; set; }

    /// <summary>The colour, if any.</summary>
    public string? Color { get; set; }

    /// <summary>Hand or Foot; left out, the service's default.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<HoldCategory>))]
    public HoldCategory? Category { get; set; }

    /// <summary>The outline (offsets from the centre), or null for a circle.</summary>
    public List<ShapePoint>? ShapePoints { get; set; }

    /// <summary>
    /// For a smooth outline, the points the user placed, sent together with the outline: as with an update, three or more
    /// are stored and the stored outline is the curve through them. Without an outline they are ignored.
    /// </summary>
    public List<ShapePoint>? ShapeControlPoints { get; set; }

    /// <summary>The name, if any.</summary>
    public string? Name { get; set; }

    /// <summary>True for a hold on the kickboard; left out, it is not.</summary>
    public bool? IsOnKickboard { get; set; }

    /// <summary>The material, if known.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<HoldMaterial>))]
    public HoldMaterial? Material { get; set; }

    /// <summary>The hand type, if known.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<HoldHandType>))]
    public HoldHandType? HandType { get; set; }
}
