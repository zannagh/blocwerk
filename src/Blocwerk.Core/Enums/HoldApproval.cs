// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>
/// Where a shared hold product, manufacturer or proposed change stands with the app admins. Approved is the zero value,
/// so every row from before approvals existed is approved.
/// </summary>
public enum HoldApproval
{
    /// <summary>Shared everywhere: offered to every hold editor, its picture and link shown to everyone.</summary>
    Approved = 0,

    /// <summary>
    /// Waiting for an app admin. Its creator uses it on their own holds; everyone else sees only its plain name on holds,
    /// and it is not offered to them.
    /// </summary>
    Waiting = 1,

    /// <summary>Turned down by an app admin: hidden from everyone but its creator, who can fix it and send it again.</summary>
    Rejected = 2,
}
