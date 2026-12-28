// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>What an app admin does for the person whose claim on a gym they approve.</summary>
public enum GymClaimApproval
{
    /// <summary>The person becomes an admin of the gym next to the current ones.</summary>
    AddAdmin = 0,

    /// <summary>The gym is handed over: the person becomes its owner and admin, the other admins become moderators.</summary>
    HandOver = 1,

    /// <summary>The gym is handed over and everybody else loses their role.</summary>
    HandOverAlone = 2,
}
