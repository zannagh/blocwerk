// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Runners;

/// <summary>What a runner is to a wall's scan jobs (<see cref="ScanRunnerRule"/>).</summary>
public enum ScanRunnerRole
{
    /// <summary>It never gets the wall's scans: another user's private runner, or one shared by a user who is no site admin.</summary>
    None = 0,

    /// <summary>The wall's own runner: assigned to the wall by one of its admins. It is preferred.</summary>
    Own = 1,

    /// <summary>
    /// An installation runner: owned by a site admin and shared by a site admin. It takes a wall's scan only when no own runner
    /// of the wall can take it now.
    /// </summary>
    Fallback = 2,
}
