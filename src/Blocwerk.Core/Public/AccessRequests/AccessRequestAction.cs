// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public.AccessRequests;

/// <summary>What a wall admin does with a pending request.</summary>
public enum AccessRequestAction
{
    /// <summary>Makes the requester a plain member.</summary>
    Approve = 0,

    /// <summary>Makes the requester a read-only guest.</summary>
    ApproveAsGuest = 1,

    /// <summary>Declines; the requester can ask again after the cool-down. The requester is told "not accepted" and nothing else.</summary>
    Decline = 2,

    /// <summary>Declines and blocks the requester from asking this wall again.</summary>
    DeclineAndBlock = 3,
}
