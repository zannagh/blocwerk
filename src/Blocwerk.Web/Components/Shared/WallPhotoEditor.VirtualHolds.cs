// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The two tools for virtual holds: make one actual, and join two that are the same hold.</summary>
public partial class WallPhotoEditor
{
    // ---- Make-actual tool: promote a virtual hold, or merge it into a detected one ----
    private Guid? _makeActualVirtualId;
    private Guid? _makeActualTargetId;

    private void HandleMakeActualClick(Hold hold)
    {
        // A fresh virtual pick always (re)selects and clears any pending merge target.
        if (hold.IsVirtual)
        {
            _makeActualVirtualId = hold.Id;
            _makeActualTargetId = null;
            return;
        }

        // A non-virtual pick only means something once a virtual hold is selected: it becomes
        // the merge target (same wall is guaranteed — all Holds belong to this wall).
        if (_makeActualVirtualId == null || _makeActualVirtualId == hold.Id)
        {
            return;
        }

        _makeActualTargetId = hold.Id;
    }

    private async Task ConfirmMakeActualMerge()
    {
        if (_makeActualVirtualId is not { } virtualId || _makeActualTargetId is not { } targetId)
        {
            return;
        }

        _makeActualVirtualId = null;
        _makeActualTargetId = null;
        EndHistory();
        await OnMergeVirtualHold.InvokeAsync((virtualId, targetId));
        ForgetShownUsage();
    }

    private async Task MakeActualAsIs()
    {
        if (_makeActualVirtualId is not { } virtualId)
        {
            return;
        }

        _makeActualVirtualId = null;
        _makeActualTargetId = null;
        EndHistory();
        await OnMakeHoldActual.InvokeAsync(virtualId);
    }

    private void CancelMakeActual()
    {
        _makeActualVirtualId = null;
        _makeActualTargetId = null;
    }

    // ---- Join tool: absorb a duplicate VIRTUAL hold into another virtual hold ----
    private Guid? _joinSurvivorId;
    private Guid? _joinDuplicateId;

    private void HandleJoinVirtualClick(Hold hold)
    {
        // Both picks must be virtual. A non-virtual tap re-selects nothing silently: it restarts the
        // pick so the hint tells the user what the tool wants, mirroring the make-actual tool.
        if (!hold.IsVirtual)
        {
            _joinSurvivorId = null;
            _joinDuplicateId = null;
            return;
        }

        if (_joinSurvivorId == null || _joinSurvivorId == hold.Id)
        {
            _joinSurvivorId = hold.Id;
            _joinDuplicateId = null;
            return;
        }

        _joinDuplicateId = hold.Id;
    }

    private async Task ConfirmJoinVirtual()
    {
        if (_joinSurvivorId is not { } survivorId || _joinDuplicateId is not { } duplicateId)
        {
            return;
        }

        _joinSurvivorId = null;
        _joinDuplicateId = null;
        EndHistory();
        await OnJoinVirtualHolds.InvokeAsync((survivorId, duplicateId));
        ForgetShownUsage();
    }

    private void CancelJoinVirtual()
    {
        _joinSurvivorId = null;
        _joinDuplicateId = null;
    }
}
