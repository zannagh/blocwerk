// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.PanelCrop;

namespace Blocwerk.Web.Controllers;

/// <summary>The body of the crop preview and the crop: a rectangle relative to the photo as shown now.</summary>
public sealed class DevicePanelCropRequest
{
    /// <summary>The refusal for a body without its rectangle.</summary>
    public const string Shape = "Send left, top, width and height (0..1 of the photo as shown now).";

    /// <summary>The crop's left edge.</summary>
    public double? Left { get; set; }

    /// <summary>The crop's top edge.</summary>
    public double? Top { get; set; }

    /// <summary>The crop's width.</summary>
    public double? Width { get; set; }

    /// <summary>The crop's height.</summary>
    public double? Height { get; set; }

    /// <summary>For the crop: the caller confirmed removing the holds it cuts off.</summary>
    public bool ConfirmRemovals { get; set; }

    /// <summary>The rectangle, or null when a side is missing (the service checks the values).</summary>
    public PanelCropRect? Rect() =>
        Left is { } l && Top is { } t && Width is { } w && Height is { } h ? new PanelCropRect(l, t, w, h) : null;
}
