// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Runners;

/// <summary>
/// Managing 3D runners from the UI: every call is a wall-admin (or runner-owner, or site-admin)
/// action and is refused from a kiosk tablet.
/// </summary>
public interface IGpuRunnerService
{
    /// <summary>Runners that can serve this wall: its own, plus other admins' shared runners.</summary>
    Task<IReadOnlyList<GpuRunnerInfo>> ListForWallAsync(Guid wallId);

    /// <summary>This wall's GPU jobs that are waiting, running, or delivered and not installed yet.</summary>
    Task<IReadOnlyList<GpuJobInfo>> ListJobsForWallAsync(Guid wallId);

    /// <summary>Creates a runner serving this wall and the caller's other walls; the key is in the result only.</summary>
    Task<GpuRunnerCreated> CreateAsync(Guid wallId, string name);

    /// <summary>The runners made for this gym (gym admin).</summary>
    Task<IReadOnlyList<GpuRunnerInfo>> ListForGymAsync(Guid gymId);

    /// <summary>Creates a runner serving every wall of the gym (gym admin); the key is in the result only.</summary>
    Task<GpuRunnerCreated> CreateForGymAsync(Guid gymId, string name);

    /// <summary>
    /// Takes a runner off the gym (any admin of it): it serves the gym's walls no more and gives back what it holds there. Its
    /// key stays; only its owner or a site admin revokes that.
    /// </summary>
    Task RemoveFromGymAsync(Guid gymId, Guid runnerId);

    /// <summary>Revokes a runner (owner or site admin); its key stops working at once and its job is requeued.</summary>
    Task RevokeAsync(Guid runnerId);

    /// <summary>
    /// Takes a revoked runner off the lists (site admin only). Its row stays, so its failures and its jobs keep the name.
    /// </summary>
    Task RemoveAsync(Guid runnerId);

    /// <summary>Whether runners are on at all (<see cref="GpuRunnerMode.Off"/> hides creating one).</summary>
    bool Enabled { get; }

    /// <summary>
    /// False in a session signed in with an API key: creating, revoking, sharing, approving and re-scoping runners
    /// is then refused (<see cref="Services.ApiKeySessionRestrictedException"/>), so the UI disables those buttons.
    /// </summary>
    bool CanChangeRunners { get; }

    /// <summary>"Other walls can use this runner" (site admin only; turning it off drops the walls' approvals).</summary>
    Task SetSharedAsync(Guid runnerId, bool shared);

    /// <summary>The walls the runner's owner administers, and which of them it serves.</summary>
    Task<IReadOnlyList<GpuRunnerWallChoice>> GetWallChoicesAsync(Guid runnerId);

    /// <summary>Adds or removes one of the owner's walls.</summary>
    Task SetServesWallAsync(Guid runnerId, Guid wallId, bool serves);

    /// <summary>
    /// Approves (or withdraws) ONE shared runner for the wall (wall admin). The wall's photos then go to that machine;
    /// a runner shared later needs its own approval.
    /// </summary>
    Task SetRunnerApprovalAsync(Guid wallId, Guid runnerId, bool approve);

    /// <summary>Every runner on the server (site admin only).</summary>
    Task<IReadOnlyList<GpuRunnerInfo>> ListAllAsync();

    /// <summary>Cancels the waiting/running GPU job of a capture (wall admin); the capture keeps its model and any older view.</summary>
    Task<bool> CancelCaptureJobAsync(Guid captureId);
}
