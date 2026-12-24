// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>Where a <see cref="Entities.WallAccessRequest"/> stands. Stored as its number; append only.</summary>
public enum AccessRequestStatus
{
    /// <summary>Waiting for a wall admin. At most one per account and wall.</summary>
    Pending = 0,

    /// <summary>Approved: the requester was made a member. The row is spent and never decides again.</summary>
    Approved = 1,

    /// <summary>Declined. The requester may ask again after the cool-down.</summary>
    Declined = 2,

    /// <summary>Declined and blocked: the requester may not ask this wall again until an admin unblocks them.</summary>
    Blocked = 3,

    /// <summary>Was blocked, and an admin took the block back: the requester may ask again at once.</summary>
    Unblocked = 4,
}
