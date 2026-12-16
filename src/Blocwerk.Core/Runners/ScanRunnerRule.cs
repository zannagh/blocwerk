// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Runners;

/// <summary>
/// Which runner may process a wall's scan (<see cref="Entities.GpuJobKind.ProcessScan"/>), in one place
/// (<c>docs/scan-processing.md</c>, "Who may do what"). A scan shows the inside of a home or a gym, so a runner gets it only
/// as the wall's own (assigned by one of the wall's admins) or as the installation's fallback (owned AND shared by a site
/// admin, or the deployment runner unless the wall opted out of it). A wall's approval of a shared runner counts for
/// nothing here, and a runner shared by a user who is no site admin never gets a scan. The fallback waits while an own runner that can process scans is online, not paused and idle.
/// </summary>
public static class ScanRunnerRule
{
    /// <summary>The runner's role for the wall's scans.</summary>
    /// <param name="assignedToWall">An admin of the wall assigned it to the wall (an active assignment).</param>
    /// <param name="shared">A site admin shared it with other walls.</param>
    /// <param name="ownerIsSiteAdmin">Its owner administers the installation.</param>
    /// <returns>Its role.</returns>
    public static ScanRunnerRole RoleOf(bool assignedToWall, bool shared, bool ownerIsSiteAdmin) =>
        assignedToWall ? ScanRunnerRole.Own
        : shared && ownerIsSiteAdmin ? ScanRunnerRole.Fallback
        : ScanRunnerRole.None;

    /// <summary>Whether a runner of <paramref name="role"/> may claim the wall's queued scan job now.</summary>
    /// <param name="role">Its role.</param>
    /// <param name="ownRunnerAvailable">An own runner of the wall (another one) that processes scans is online, not paused and idle.</param>
    /// <returns>Whether it may claim.</returns>
    public static bool MayClaim(ScanRunnerRole role, bool ownRunnerAvailable) =>
        role == ScanRunnerRole.Own || (role == ScanRunnerRole.Fallback && !ownRunnerAvailable);

    /// <summary>Whether a runner of <paramref name="role"/> may keep working on a job it holds (fetch files, report, deliver).</summary>
    /// <param name="role">Its role.</param>
    /// <returns>Whether it may.</returns>
    public static bool MayHold(ScanRunnerRole role) => role != ScanRunnerRole.None;
}
