// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Pages.Walls.BoulderPage;

/// <summary>
/// Who is looking at the boulder page, as far as it decides what is <em>shown</em>. No check of the services depends on
/// this: every action is allowed or refused there.
/// </summary>
internal sealed class BoulderViewer
{
    public Guid UserId { get; set; }

    public bool IsAnonymous { get; set; }

    public bool IsGuest { get; set; }

    /// <summary>Gets or sets a value indicating whether a signed-in non-member came by a share link: anonymous for every write, but told how to join.</summary>
    public bool IsShareGuest { get; set; }

    public bool CanWriteAttempts { get; set; }

    public bool IsCreator { get; set; }

    public bool IsSetter { get; set; }

    public bool IsAdmin { get; set; }

    /// <summary>Gets or sets a value indicating whether this is an administrator of the installation, on their own device: may remove anyone's comment or clip, as a wall admin may.</summary>
    public bool IsAppAdmin { get; set; }

    public bool ReadOnly => IsAnonymous || IsGuest;

    public bool CanModerate => IsAdmin || IsAppAdmin;

    /// <summary>Gets a value indicating whether the viewer added or set the boulder, or runs the wall.</summary>
    public bool SetOrRuns => IsCreator || IsSetter || IsAdmin;

    /// <summary>
    /// Gets a value indicating whether the viewer may act on the boulder: the one client-side mirror of the server's rule
    /// (<c>BoulderService.CanManageBoulderAsync</c>): creator, any setter, or a wall admin. Anonymous kiosk viewers are
    /// never any of those.
    /// </summary>
    public bool CanManage => !ReadOnly && SetOrRuns;

    /// <summary>
    /// A live/published boulder the creator, a setter, OR a wall admin may still fully re-edit (holds and rules) — allowed
    /// even after another climber has sent it: the holds are edited in place and the existing ascents stay attached (the
    /// server enforces the same rule). Drafts and historic boulders have their own revise links elsewhere.
    /// </summary>
    public bool CanFullRevise(Boulder? boulder) => SetOrRuns && !IsAnonymous && boulder is { IsDraft: false, IsHistoric: false };

    public void Reset()
    {
        (IsAnonymous, IsGuest, CanWriteAttempts, IsShareGuest) = (false, false, false, false);
        UserId = Guid.Empty;
        (IsCreator, IsSetter, IsAdmin, IsAppAdmin) = (false, false, false, false);
    }
}
