// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>What a demo look-over choice (<see cref="Entities.DemoLookOverChoice"/>) is about.</summary>
public enum DemoLookOverKind
{
    /// <summary>The source wall's name.</summary>
    WallName,

    /// <summary>A segment's name.</summary>
    SegmentName,

    /// <summary>A style the wall added.</summary>
    StyleName,

    /// <summary>A hold type the wall added.</summary>
    HoldTypeName,

    /// <summary>A published boulder's name.</summary>
    BoulderName,

    /// <summary>The wall's own photo. No longer asked for: the demo shows its centre panel's. A stored answer stays in force.</summary>
    WallPhoto,

    /// <summary>A live panel's photo (and the scan view's zoom made for it).</summary>
    PanelPhoto,
}
