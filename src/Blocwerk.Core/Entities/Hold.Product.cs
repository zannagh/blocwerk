// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>Which shared hold product this hold is (<see cref="HoldProduct"/>).</summary>
public partial class Hold
{
    /// <summary>
    /// The product, or null when unknown. It belongs to the physical hold: a linked twin on another panel gets it too,
    /// a re-found hold keeps it, and a hold marked "changed" loses it (<see cref="ForgetMountedHold"/>).
    /// </summary>
    public Guid? HoldProductId { get; set; }

    /// <summary>Which hold of the product's set this is (<see cref="HoldSetMember.Id"/>), or null. An id the set no longer has reads as null.</summary>
    public Guid? SetMemberId { get; set; }

    /// <summary>How this hold is mounted; null when nobody said, or the product takes only one way.</summary>
    public HoldMounts? Mount { get; set; }
}
