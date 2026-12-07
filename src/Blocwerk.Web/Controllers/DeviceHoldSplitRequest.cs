// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Web.Controllers;

/// <summary>The body of the split preview and the split.</summary>
public sealed class DeviceHoldSplitRequest
{
    /// <summary>The refusal for a body without its stroke.</summary>
    public const string StrokeShape = "Send stroke: at least two points { x, y } (0..1 of the hold's photo) drawn across the hold.";

    /// <summary>The cut, as points on the hold's photo (0..1).</summary>
    public IReadOnlyList<NormalizedPoint>? Stroke { get; set; }

    /// <summary>For the split: the boulders that move to the new, smaller part.</summary>
    public IReadOnlyCollection<Guid>? BouldersOnSmallerPart { get; set; }

    /// <summary>For the split: true to move the panel links to the smaller part; left out, with the part most boulders use.</summary>
    public bool? PanelLinksToSmaller { get; set; }
}
