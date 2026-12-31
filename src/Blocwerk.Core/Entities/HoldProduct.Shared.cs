// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>How a product is mounted, which holds a set has and what it costs.</summary>
public partial class HoldProduct
{
    public HoldMounts Mounts { get; set; }

    /// <summary>The holds of the set in order; null or empty: not a set.</summary>
    public List<HoldSetMember>? SetMembers { get; set; }

    public List<HoldPrice>? Prices { get; set; }

    /// <summary>The wall it was added on (no relation: the product is nobody's row): while it waits for approval, that wall shows its link and picture to everybody.</summary>
    public Guid? CreatedOnWallId { get; set; }
}
